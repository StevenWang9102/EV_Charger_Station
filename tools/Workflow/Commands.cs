using System.Diagnostics;
using System.Text;

namespace Workflow;

internal sealed class WorkflowException(string message) : Exception(message);

internal static class Commands
{
    internal static async Task<(int ExitCode, string Output, string Error)> RunAsync(
        string executable, IEnumerable<string> arguments, string directory, TimeSpan timeout, string? input = null)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = input is not null,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (input is not null)
            start.StandardInputEncoding = new UTF8Encoding(false);
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new WorkflowException($"Could not start {executable}.");
        using var limit = new CancellationTokenSource(timeout);
        var output = process.StandardOutput.ReadToEndAsync(limit.Token);
        var error = process.StandardError.ReadToEndAsync(limit.Token);
        try
        {
            if (input is not null)
            {
                await process.StandardInput.WriteAsync(input.AsMemory(), limit.Token);
                process.StandardInput.Close();
            }
            await process.WaitForExitAsync(limit.Token);
            return (process.ExitCode, await output, await error);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException($"{executable} exceeded its time limit.");
        }
    }
}

internal static class Git
{
    internal static string Run(string directory, params string[] arguments)
    {
        var result = Commands.RunAsync("git", arguments, directory, TimeSpan.FromMinutes(2)).GetAwaiter().GetResult();
        if (result.ExitCode != 0)
            throw new WorkflowException($"git {arguments[0]} failed: {result.Error.Trim()}");
        return result.Output;
    }

    internal static string Revision(string workspace) => Run(workspace, "rev-parse", "HEAD").Trim();

    internal static void RequireRevision(string workspace, string expected)
    {
        if (Revision(workspace) != expected)
            throw new WorkflowException($"Workspace revision changed from {expected}: {workspace}");
    }

    internal static void RequireClean(string workspace, bool trackedOnly = false)
    {
        if (Run(workspace, "status", "--porcelain", trackedOnly ? "--untracked-files=no" : "--untracked-files=all").Length != 0)
            throw new WorkflowException($"Expected a clean workspace: {workspace}");
    }
}

internal sealed class ScratchDirectory : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("ev-workflow-");

    internal string Path => directory.FullName;

    public void Dispose()
    {
        directory.Refresh();
        if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new WorkflowException($"Temporary directory moved before cleanup: {Path}");
        directory.Delete(recursive: true);
    }
}

internal sealed class Worktree : IDisposable
{
    private readonly string repo;

    internal Worktree(string repo, string scratch, string name, string revision)
    {
        this.repo = repo;
        Path = System.IO.Path.GetFullPath(System.IO.Path.Combine(scratch, name));
        if (System.IO.Path.GetDirectoryName(Path) != scratch || System.IO.Path.Exists(Path))
            throw new WorkflowException($"Invalid workflow worktree path: {Path}");
        Git.Run(repo, "worktree", "add", "--detach", Path, revision);
    }

    internal string Path { get; }

    public void Dispose()
    {
        if ((File.GetAttributes(Path) & FileAttributes.ReparsePoint) != 0)
            throw new WorkflowException($"Worktree moved before cleanup: {Path}");
        Git.Run(repo, "worktree", "remove", "--force", Path);
    }
}
