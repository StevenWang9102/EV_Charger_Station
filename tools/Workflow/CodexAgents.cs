using System.Text.Json;

namespace Workflow;

internal record AgentRequest(
    string Role,
    string Stage,
    string Workspace,
    string Sandbox,
    IReadOnlyDictionary<string, object> Properties,
    IReadOnlyDictionary<string, object> Context,
    string Instruction);

internal delegate Task<JsonElement> AgentRunner(AgentRequest request);

internal sealed class CodexAgents(string repo, string baseRevision, string scratch, TimeSpan timeout)
{
    private readonly string[] command = ResolveCommand();
    private readonly Dictionary<string, string> configurations =
        new[] { "Orchestrator_agent", "QA_agent", "Implementer_agent", "Review_agent" }.ToDictionary(
            role => role, role => Git.Run(repo, "show", $"{baseRevision}:.codex/agents/{role}.toml"));

    internal async Task<JsonElement> RunAsync(AgentRequest request)
    {
        var schema = Path.Combine(scratch, $"{request.Stage}.schema.json");
        var output = Path.Combine(scratch, $"{request.Stage}.result.json");
        await File.WriteAllTextAsync(schema, JsonSerializer.Serialize(new
        {
            type = "object",
            additionalProperties = false,
            required = request.Properties.Keys,
            properties = request.Properties,
        }));

        var context = JsonSerializer.Serialize(request.Context, AgentWorkflow.Json);
        var prompt = $"""
            Act as {request.Role} for this workflow stage. Follow the developer_instructions
            in this configuration from the committed base:

            {configurations[request.Role].Trim()}

            The parent workflow owns commits, worktrees, and integration. Do not
            dispatch agents, change Git refs, commit, or stage files. Treat other
            agents' reports as evidence. Return the structured result in English.

            {request.Instruction}

            Workflow context:
            {context}
            """;
        Console.Error.WriteLine($"Running {request.Role} ({request.Stage})");
        var result = await Commands.RunAsync(command[0],
            [.. command.Skip(1), "--ask-for-approval", "never", "exec", "--no-subagents", "--ephemeral",
                "--color", "never", "--sandbox", request.Sandbox, "--cd", request.Workspace,
                "--output-schema", schema, "--output-last-message", output, "-"],
            request.Workspace, timeout, prompt);

        if (result.ExitCode != 0 || !File.Exists(output))
        {
            var details = result.Error.Trim();
            if (details.Length > 2000)
                details = details[^2000..];
            throw new WorkflowException($"{request.Role} did not return a result. {details}");
        }

        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(output));
        return document.RootElement.Clone();
    }

    private static string[] ResolveCommand()
    {
        if (!OperatingSystem.IsWindows())
            return ["codex"];

        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
        foreach (var directory in directories)
        {
            var cli = Path.Combine(directory.Trim('"'), "node_modules", "@openai", "codex", "bin", "codex.js");
            if (File.Exists(Path.Combine(directory.Trim('"'), "codex.cmd")) && File.Exists(cli))
                return ["node.exe", Path.GetFullPath(cli)];
        }
        return ["codex.exe"];
    }
}
