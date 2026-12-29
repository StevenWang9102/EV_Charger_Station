using System.Text.Json;
using System.Text.Json.Serialization;

namespace Workflow;

internal sealed record Plan(string Scope, string[] Assignments, string[] AcceptanceCriteria, string[] WritePaths);
internal sealed record ReviewFinding(string Severity, string File, int Line, string Impact, string RequiredChange);
internal sealed record Verdict(string Revision, string Status, string[] Evidence,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReviewFinding[]? Findings = null);

internal sealed class AgentWorkflow(string repo, string scratch, AgentRunner runAgent, TextWriter output)
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly object Text = new { type = "string" };
    private static readonly object TextList = new { type = "array", items = Text };
    private static readonly string[] QaStatuses = ["pass", "fail", "blocked"];
    private static readonly string[] ReviewStatuses = ["approved", "changes_requested", "blocked"];
    private static readonly string[] FixStatuses = ["ready", "blocked"];
    private static readonly object ReviewFindings = new
    {
        type = "array",
        items = new
        {
            type = "object",
            additionalProperties = false,
            required = new[] { "severity", "file", "line", "impact", "required_change" },
            properties = new
            {
                severity = new { type = "string", @enum = new[] { "blocking", "non_blocking" } },
                file = Text,
                line = new { type = "integer" },
                impact = Text,
                required_change = Text,
            },
        },
    };
    private static readonly Dictionary<string, object> PlanProperties = new()
    {
        ["scope"] = Text,
        ["assignments"] = TextList,
        ["acceptance_criteria"] = TextList,
        ["write_paths"] = TextList,
    };

    internal async Task<int> RunAsync(string mode, string task, int attempts, string baseRevision)
    {
        string? branch = null;
        if (mode == "qa-fix")
        {
            branch = Git.Run(repo, "symbolic-ref", "HEAD").Trim();
            Git.RequireRevision(repo, baseRevision);
            Git.RequireClean(repo);
        }

        Publish("start", new { mode, revision = baseRevision });
        var context = new Dictionary<string, object>
        {
            ["mode"] = mode,
            ["task"] = task,
            ["revision"] = baseRevision,
        };
        Plan plan;
        Verdict findings;
        using (var baseline = new Worktree(repo, scratch, "baseline", baseRevision))
        {
            var response = await runAgent(new AgentRequest(
                "Orchestrator_agent", "plan", baseline.Path, "read-only", PlanProperties, context,
                """
                Plan only. Identify scope, role assignments, affected modules, and concrete acceptance criteria.
                For qa-fix, list the narrowest repository-relative files or directories a fix may change
                in write_paths, using forward slashes. Otherwise, return an empty write_paths list.
                """));
            plan = ValidatePlan(response);
            Git.RequireRevision(baseline.Path, baseRevision);
            Git.RequireClean(baseline.Path, trackedOnly: true);
            Publish("plan", plan);
            if (mode == "plan")
                return 0;

            context["plan"] = plan;
            findings = await CheckAsync(
                "QA_agent", "baseline-qa", baseline.Path, "workspace-write", QaStatuses, context,
                "Test the acceptance criteria. Report fail only for a reproduced issue within scope. "
                + "Include reproduction steps, expected and actual behavior, and check results.");
            Publish("baseline-qa", findings);
            if (mode == "qa" || findings.Status != "fail")
                return findings.Status == "pass" ? 0 : 1;
        }

        if (plan.WritePaths.Length == 0)
            throw new WorkflowException("The plan did not authorize any write paths.");

        context["base_revision"] = baseRevision;
        context["baseline_qa"] = findings;
        var candidate = baseRevision;
        using var fix = new Worktree(repo, scratch, "fix", baseRevision);
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            context["revision"] = candidate;
            var fixedResult = await CheckAsync(
                "Implementer_agent", $"fix-{attempt}", fix.Path, "workspace-write", FixStatuses, context,
                "Fix the reproduced defect within plan.write_paths. Address prior feedback and self-check. "
                + "Report the starting revision and leave edits unstaged.");
            Publish($"fix-{attempt}", fixedResult);
            if (fixedResult.Status == "blocked")
                return 1;

            candidate = CommitCandidate(fix.Path, baseRevision, candidate, plan.WritePaths);
            context["revision"] = candidate;
            context["fix"] = fixedResult;
            var (qa, review) = await VerifyAsync(attempt, candidate, context);
            Publish($"qa-{attempt}", qa);
            Publish($"review-{attempt}", review);
            if (qa.Status == "blocked" || review.Status == "blocked")
                return 1;
            if (qa.Status == "pass" && review.Status == "approved")
            {
                if (qa.Revision != candidate || review.Revision != candidate)
                    throw new WorkflowException("QA and review must approve the exact candidate revision.");
                Git.RequireRevision(repo, baseRevision);
                if (Git.Run(repo, "symbolic-ref", "HEAD").Trim() != branch)
                    throw new WorkflowException("The integration branch changed during the workflow.");
                Git.RequireClean(repo);
                Git.Run(repo, "merge", "--ff-only", candidate);
                Git.RequireRevision(repo, candidate);
                Publish("integrated", new { revision = candidate, branch });
                return 0;
            }
            context["candidate_qa"] = qa;
            context["candidate_review"] = review;
        }
        throw new WorkflowException($"No candidate passed QA and review after {attempts} fix attempt(s).");
    }

    private async Task<(Verdict Qa, Verdict Review)> VerifyAsync(
        int attempt, string candidate, IReadOnlyDictionary<string, object> context)
    {
        using var qa = new Worktree(repo, scratch, $"qa-{attempt}", candidate);
        using var review = new Worktree(repo, scratch, $"review-{attempt}", candidate);
        var qaCheck = CheckAsync("QA_agent", $"qa-{attempt}", qa.Path, "workspace-write", QaStatuses, context,
            "Run the original reproduction and relevant regression checks on this candidate revision.");
        var reviewCheck = CheckAsync("Review_agent", $"review-{attempt}", review.Path, "read-only", ReviewStatuses, context,
            "Review the diff and affected callers from base_revision to revision. Apply AGENTS.md's review standard. "
            + "Return concrete evidence and structured findings for this revision.");
        await Task.WhenAll(qaCheck, reviewCheck);
        return (await qaCheck, await reviewCheck);
    }

    private async Task<Verdict> CheckAsync(string role, string stage, string workspace, string sandbox,
        string[] statuses, IReadOnlyDictionary<string, object> context, string instruction)
    {
        var expected = (string)context["revision"];
        Git.RequireRevision(workspace, expected);
        var properties = new Dictionary<string, object>
        {
            ["revision"] = Text,
            ["status"] = new { type = "string", @enum = statuses },
            ["evidence"] = TextList,
        };
        if (role == "Review_agent")
            properties["findings"] = ReviewFindings;
        var response = await runAgent(new AgentRequest(role, stage, workspace, sandbox, properties, context, instruction));
        Git.RequireRevision(workspace, expected);
        var verdict = response.Deserialize<Verdict>(Json);
        if (verdict is null || verdict.Revision != expected || !statuses.Contains(verdict.Status)
            || !ValidList(verdict.Evidence) || verdict.Evidence.Length == 0)
            throw new WorkflowException($"{role} returned invalid evidence for revision {expected}.");
        if (role == "Review_agent")
            ValidateReview(verdict);
        if (role != "Implementer_agent")
            Git.RequireClean(workspace, trackedOnly: true);
        return verdict;
    }

    private static void ValidateReview(Verdict review)
    {
        if (review.Findings is null || review.Findings.Any(finding => finding is null
            || finding.Severity is not ("blocking" or "non_blocking")
            || !IsRepositoryPath(finding.File) || finding.Line < 1
            || string.IsNullOrWhiteSpace(finding.Impact) || string.IsNullOrWhiteSpace(finding.RequiredChange)))
            throw new WorkflowException("Review_agent must provide structured findings with severity, file, line, impact, and action.");

        var hasBlocker = review.Findings.Any(finding => finding.Severity == "blocking");
        if (review.Status == "approved" && hasBlocker)
            throw new WorkflowException("Review_agent cannot approve a revision with a blocking finding.");
        if (review.Status == "changes_requested" && !hasBlocker)
            throw new WorkflowException("Review_agent must give a blocking finding when requesting changes.");
    }

    private static Plan ValidatePlan(JsonElement response)
    {
        var plan = response.Deserialize<Plan>(Json);
        if (plan is null || string.IsNullOrWhiteSpace(plan.Scope) || !ValidList(plan.Assignments)
            || plan.Assignments.Length == 0 || !ValidList(plan.AcceptanceCriteria)
            || plan.AcceptanceCriteria.Length == 0 || !ValidList(plan.WritePaths))
            throw new WorkflowException("The orchestrator returned an invalid plan.");
        foreach (var path in plan.WritePaths)
        {
            if (!IsRepositoryPath(path))
                throw new WorkflowException($"Invalid planned write path: {path}");
        }
        return plan;
    }

    private static bool IsRepositoryPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && !path.Contains('\\') && !path.Contains(':')
        && path.Split('/').All(part => part is not ("" or "." or ".."));

    private static bool ValidList(string[]? values) =>
        values is not null && values.All(value => !string.IsNullOrWhiteSpace(value));

    private static string CommitCandidate(string workspace, string baseRevision, string previous, string[] writePaths)
    {
        Git.Run(workspace, "add", "--all");
        RequireWriteScope(Git.Run(workspace, "diff", "--cached", "--name-only", "--no-renames", "-z", baseRevision),
            writePaths);
        if (Git.Run(workspace, "diff", "--cached", "--name-only", "-z", previous).Length == 0)
            throw new WorkflowException("The fix did not change the candidate revision.");
        Git.Run(workspace, "diff", "--cached", "--check", baseRevision);
        Git.Run(workspace, previous == baseRevision
            ? ["commit", "-m", "fix: resolve workflow findings"]
            : ["commit", "--amend", "-m", "fix: resolve workflow findings"]);
        var candidate = Git.Revision(workspace);
        var parents = Git.Run(workspace, "rev-list", "--parents", "-n", "1", candidate)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parents.Length != 2 || parents[1] != baseRevision)
            throw new WorkflowException("The candidate must have exactly one parent, the planned base.");
        RequireWriteScope(Git.Run(workspace, "diff", "--name-only", "--no-renames", "-z", baseRevision, candidate),
            writePaths);
        Git.RequireClean(workspace);
        return candidate;
    }

    private static void RequireWriteScope(string changed, string[] writePaths)
    {
        var files = changed.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        if (files.Length == 0)
            throw new WorkflowException("The fix produced no changes relative to the base revision.");
        foreach (var file in files)
        {
            if (!writePaths.Any(path => file == path || file.StartsWith(path + "/", StringComparison.Ordinal)))
                throw new WorkflowException($"The fix changed a path outside the plan: {file}");
        }
    }

    private void Publish(string stage, object result)
    {
        var record = JsonSerializer.SerializeToElement(result, Json).EnumerateObject()
            .ToDictionary(property => property.Name, property => (object)property.Value);
        record.Add("stage", stage);
        output.WriteLine(JsonSerializer.Serialize(record, Json));
        output.Flush();
    }
}
