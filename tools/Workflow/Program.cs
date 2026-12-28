using Workflow;

const string usage = "dotnet run --project tools/Workflow -- <plan|qa|qa-fix> \"task\" [--max-attempts N] [--timeout SECONDS]";
if (args is ["--help"] or ["-h"])
{
    Console.WriteLine(usage);
    return 0;
}

if (args.Length < 2 || args[0] is not ("plan" or "qa" or "qa-fix") || string.IsNullOrWhiteSpace(args[1]))
{
    Console.Error.WriteLine(usage);
    return 2;
}

var attempts = 3;
var timeout = 900;
for (var index = 2; index < args.Length; index += 2)
{
    if (index + 1 >= args.Length || !int.TryParse(args[index + 1], out var value) || value < 1)
    {
        Console.Error.WriteLine(usage);
        return 2;
    }

    switch (args[index])
    {
        case "--max-attempts": attempts = value; break;
        case "--timeout": timeout = value; break;
        default:
            Console.Error.WriteLine(usage);
            return 2;
    }
}

try
{
    var repo = Git.Run(Directory.GetCurrentDirectory(), "rev-parse", "--show-toplevel").Trim();
    using var scratch = new ScratchDirectory();
    var baseRevision = Git.Revision(repo);
    var agents = new CodexAgents(repo, baseRevision, scratch.Path, TimeSpan.FromSeconds(timeout));
    var workflow = new AgentWorkflow(repo, scratch.Path, agents.RunAsync, Console.Out);
    return await workflow.RunAsync(args[0], args[1], attempts, baseRevision);
}
catch (Exception error) when (error is WorkflowException or IOException or UnauthorizedAccessException
    or System.ComponentModel.Win32Exception or System.Text.Json.JsonException or TimeoutException)
{
    Console.Error.WriteLine($"Workflow stopped: {error.Message}");
    return 1;
}
