// @implements repository-locations, sync-repository
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Xcmd.Infrastructure.Git;

// One Git run in a repository directory. AllowExitOne accepts exit code 1, which some commands
// use for a normal result, for example "git diff --no-index" when the files differ.
internal sealed record GitCommand(string Root, string[] Arguments, bool AllowExitOne = false, int TimeoutSeconds = 30);

internal static class GitHistoryProcess
{
    public static async Task<string> TextAsync(string root, string[] arguments, CancellationToken cancellationToken, bool allowExitOne = false)
    {
        using var buffer = new MemoryStream();
        await RunAsync(new(root, arguments, allowExitOne), buffer, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    public static Task RunAsync(string root, string[] arguments, Stream output, CancellationToken cancellationToken) =>
        RunAsync(new(root, arguments), output, cancellationToken);

    public static async Task RunAsync(GitCommand command, Stream output, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(command.TimeoutSeconds));
        try
        {
            using var process = Process.Start(StartInfo(command)) ?? throw new IOException("Git could not be started.");
            try
            {
                await WaitAsync(process, output, command.AllowExitOne, timeout.Token).ConfigureAwait(false);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
        catch (Win32Exception error) { throw new IOException("Git could not be started: " + error.Message, error); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { throw new IOException($"Git did not finish within {command.TimeoutSeconds} seconds."); }
    }

    private static ProcessStartInfo StartInfo(GitCommand command)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = command.Root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var key in start.Environment.Keys.Where(key => key.StartsWith("GIT_", StringComparison.Ordinal)).ToArray())
            start.Environment.Remove(key);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var argument in new[] { "--no-pager", "--no-optional-locks", "-c", "core.quotepath=false", "-c", "color.ui=false" }.Concat(command.Arguments))
            start.ArgumentList.Add(argument);
        return start;
    }

    private static async Task WaitAsync(Process process, Stream output, bool allowExitOne, CancellationToken token)
    {
        var error = process.StandardError.ReadToEndAsync(token);
        var read = process.StandardOutput.BaseStream.CopyToAsync(output, token);
        await Task.WhenAll(read, process.WaitForExitAsync(token)).ConfigureAwait(false);
        var message = await error.ConfigureAwait(false);
        if (process.ExitCode != 0 && !(allowExitOne && process.ExitCode == 1))
            throw new IOException("Git: " + message.Trim());
    }
}
