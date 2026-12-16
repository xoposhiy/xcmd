// @implements external-launch, repository-status
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Xcmd.Infrastructure.Commands;

internal static class StatusCommand
{
    public static async Task<string?> ReadAsync(string executable, IEnumerable<string> arguments, TimeSpan timeout, CancellationToken token)
    {
        var start = StartInfo(executable, arguments);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(timeout);
        try
        {
            return await RunAsync(start, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
        catch (Exception error) when (error is IOException or Win32Exception or InvalidOperationException) { return null; }
    }

    private static ProcessStartInfo StartInfo(string executable, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        start.Environment["GH_PROMPT_DISABLED"] = "1";
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        return start;
    }

    private static async Task<string?> RunAsync(ProcessStartInfo start, CancellationToken token)
    {
        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(token);
            await Task.WhenAll(output, process.StandardError.ReadToEndAsync(token), process.WaitForExitAsync(token)).ConfigureAwait(false);
            return process.ExitCode == 0 ? await output.ConfigureAwait(false) : null;
        }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
    }
}
