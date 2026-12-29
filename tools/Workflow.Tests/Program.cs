using System.Collections.Concurrent;
using System.Text.Json;
using Workflow;

(string Name, Func<Fixture, Task> Run)[] tests =
[
    ("Plan and QA stop before a fix", async fixture =>
    {
        Check(await fixture.RunAsync("plan") == 0, "Plan failed.");
        Check(fixture.Calls.Keys.SequenceEqual(["plan"]), "Plan dispatched another role.");
        fixture.Calls.Clear();
        Check(await fixture.RunAsync("qa") == 1, "QA should report the reproduced issue.");
        Check(fixture.Calls.Keys.ToHashSet().SetEquals(["plan", "baseline-qa"]), "QA started a fix.");
        fixture.Unchanged();
    }),
    ("QA and review approve the integrated revision", async fixture =>
    {
        Check(await fixture.RunAsync("qa-fix") == 0, "Integration failed.");
        var qa = fixture.Calls["qa-1"];
        var review = fixture.Calls["review-1"];
        Check(qa.Workspace != review.Workspace, "QA and Review shared a worktree.");
        Check(qa.Revision == review.Revision && qa.Revision == Git.Revision(fixture.Repo),
            "Integration used a different revision.");
        Check(Git.Run(fixture.Repo, "rev-parse", "HEAD^").Trim() == fixture.Base, "Unexpected integrated history.");
    }),
    ("Stale approval is rejected", async fixture =>
    {
        fixture.Overrides["review-1"] = result => result with { Revision = fixture.Base };
        await Reject(() => fixture.RunAsync("qa-fix"), "invalid evidence");
        fixture.Unchanged();
    }),
    ("Both checks repeat on a revised candidate", async fixture =>
    {
        fixture.Overrides["review-1"] = result => result with
        {
            Status = "changes_requested",
            Findings = [BlockingFinding()],
        };
        Check(await fixture.RunAsync("qa-fix") == 0, "Second candidate was not integrated.");
        var first = fixture.Calls["qa-1"].Revision;
        var second = fixture.Calls["qa-2"].Revision;
        Check(first != second && second == fixture.Calls["review-2"].Revision, "A check reused a stale revision.");
        Check(second == Git.Revision(fixture.Repo), "Integration did not use the second candidate.");
        Check(Git.Run(fixture.Repo, "rev-parse", "HEAD^").Trim() == fixture.Base, "A rejected candidate entered history.");
    }),
    ("Blocking findings reject approval even when QA passes", async fixture =>
    {
        fixture.Overrides["review-1"] = result => result with { Findings = [BlockingFinding()] };
        await Reject(() => fixture.RunAsync("qa-fix"), "cannot approve");
        fixture.Unchanged();
    }),
    ("Review rejection requires a blocking finding", async fixture =>
    {
        fixture.Overrides["review-1"] = result => result with { Status = "changes_requested" };
        await Reject(() => fixture.RunAsync("qa-fix"), "must give a blocking finding");
        fixture.Unchanged();
    }),
    ("Approval must include the findings list", async fixture =>
    {
        fixture.Overrides["review-1"] = result => result with { Findings = null };
        await Reject(() => fixture.RunAsync("qa-fix"), "must provide structured findings");
        fixture.Unchanged();
    }),
    ("Blocked and failed checks prevent integration", async fixture =>
    {
        fixture.Overrides["qa-1"] = result => result with { Status = "blocked" };
        Check(await fixture.RunAsync("qa-fix") == 1, "Blocked QA should stop.");
        fixture.Unchanged();
        fixture.Overrides["qa-1"] = result => result with { Status = "fail" };
        await Reject(() => fixture.RunAsync("qa-fix", attempts: 1), "No candidate passed");
        fixture.Unchanged();
    }),
    ("Out-of-scope edits are rejected", async fixture =>
    {
        fixture.FixFile = "unrelated.txt";
        await Reject(() => fixture.RunAsync("qa-fix"), "outside the plan");
        Check(!fixture.Calls.ContainsKey("qa-1"), "An out-of-scope candidate reached verification.");
        fixture.Unchanged();
    }),
];

foreach (var test in tests)
{
    using var fixture = new Fixture();
    await test.Run(fixture);
    Console.WriteLine($"PASS {test.Name}");
}
Console.WriteLine($"{tests.Length} workflow checks passed.");

static ReviewFinding BlockingFinding() =>
    new("blocking", "station.txt", 1, "Regresses the expected station state.", "Preserve the agreed state.");

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static async Task Reject(Func<Task<int>> run, string expected)
{
    try
    {
        await run();
    }
    catch (WorkflowException error) when (error.Message.Contains(expected, StringComparison.Ordinal))
    {
        return;
    }
    throw new InvalidOperationException($"Workflow should have rejected: {expected}");
}

internal sealed class Fixture : IDisposable
{
    private readonly ScratchDirectory scratch = new();

    internal Fixture()
    {
        Repo = Directory.CreateDirectory(Path.Combine(scratch.Path, "repo")).FullName;
        Git.Run(Repo, "init", "-b", "main");
        Git.Run(Repo, "config", "user.name", "Workflow Test");
        Git.Run(Repo, "config", "user.email", "test@example.com");
        File.WriteAllText(Path.Combine(Repo, "station.txt"), "baseline\n");
        Git.Run(Repo, "add", "station.txt");
        Git.Run(Repo, "commit", "-m", "test baseline");
        Base = Git.Revision(Repo);
    }

    internal string Repo { get; }
    internal string Base { get; }
    internal string FixFile { get; set; } = "station.txt";
    internal ConcurrentDictionary<string, (string Revision, string Workspace)> Calls { get; } = new();
    internal Dictionary<string, Func<Verdict, Verdict>> Overrides { get; } = new();

    internal Task<int> RunAsync(string mode, int attempts = 3) =>
        new AgentWorkflow(Repo, scratch.Path, RunAgentAsync, TextWriter.Null)
            .RunAsync(mode, "Verify station state", attempts, Base);

    internal void Unchanged()
    {
        Git.RequireRevision(Repo, Base);
        Git.RequireClean(Repo);
    }

    private Task<JsonElement> RunAgentAsync(AgentRequest request)
    {
        Calls[request.Stage] = (Git.Revision(request.Workspace), request.Workspace);
        if (request.Stage == "plan")
        {
            var paths = (string)request.Context["mode"] == "qa-fix" ? new[] { "station.txt" } : [];
            return Result(new Plan("Station state", ["QA_agent verifies station state."],
                ["The station state is correct."], paths));
        }

        var status = request.Role switch
        {
            "Implementer_agent" => "ready",
            "Review_agent" => "approved",
            _ => request.Stage == "baseline-qa" ? "fail" : "pass",
        };
        if (request.Role == "Implementer_agent")
            File.WriteAllText(Path.Combine(request.Workspace, FixFile), request.Stage + "\n");
        var verdict = new Verdict((string)request.Context["revision"], status, ["Simulated evidence"],
            request.Role == "Review_agent" ? [] : null);
        if (Overrides.TryGetValue(request.Stage, out var apply))
            verdict = apply(verdict);
        return Result(verdict);
    }

    private static Task<JsonElement> Result<T>(T result) =>
        Task.FromResult(JsonSerializer.SerializeToElement(result, AgentWorkflow.Json));

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            var objects = new DirectoryInfo(Path.Combine(Repo, ".git", "objects"));
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
            };
            foreach (var file in objects.EnumerateFiles("*", options))
                file.IsReadOnly = false;
        }
        scratch.Dispose();
    }
}
