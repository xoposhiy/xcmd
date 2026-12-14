// @tests quality-checks
using Xunit;

namespace UiChecks.Tests;

public sealed class CompilerPolicyTests
{
    [Fact]
    public async Task CompilerAcceptsPurePathsAndAwaitedWorkAndRejectsPolicyViolations()
    {
        using var fixture = new CompilerFixture();
        await fixture.Initialize();
        await fixture.Write("Allowed", "namespace Xcmd.Core; public static class Allowed { public static async Task<string> ReadAsync(string path, CancellationToken token) { await Task.Delay(1, token); return Path.GetFileName(path); } }");
        var allowed = await fixture.Build();
        Assert.True(allowed.ExitCode == 0, allowed.Output);

        (string Name, string Body, string Diagnostic)[] cases =
        [
            ("FileApi", "public static bool Run() => System.IO.File.Exists(\"x\");", "RS0030"),
            ("ProcessApi", "public static int Run() => System.Diagnostics.Process.GetCurrentProcess().Id;", "RS0030"),
            ("ClockApi", "public static DateTime Run() => DateTime.UtcNow;", "RS0030"),
            ("WorkingDirectory", "public static string Run() => Environment.CurrentDirectory;", "RS0030"),
            ("EnvironmentRead", "public static string? Run() => Environment.GetEnvironmentVariable(\"XCMD_TEST\");", "RS0030"),
            ("SystemFolder", "public static string Run() => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);", "RS0030"),
            ("BlockingWait", "public static bool Run(Task task) => task.Wait(TimeSpan.FromSeconds(1));", "RS0030"),
            ("BlockingResult", "public static int Run(Task<int> task) => task.Result;", "RS0030"),
            ("BlockingAwaiter", "public static int Run(Task<int> task) => task.ConfigureAwait(false).GetAwaiter().GetResult();", "RS0030"),
            ("BlockingSleep", "public static void Run() => Thread.Sleep(TimeSpan.FromMilliseconds(1));", "RS0030"),
            ("NativeInterop", "[System.Runtime.InteropServices.DllImport(\"native\")] public static extern int Run();", "RS0030"),
            ("Cancellation", "public static async Task Run(CancellationToken cancellationToken) { await Task.Delay(1); }", "CA2016"),
            ("Comparison", "public static int Run(string left, string right) => string.Compare(left, right);", "CA1309")
        ];
        foreach (var (name, body, _) in cases)
            await fixture.Write(name, $"namespace Xcmd.Core; public static class {name} {{ {body} }}");
        await fixture.Write("WrongNamespace", "namespace Wrong; public class WrongNamespace { }");

        var rejected = await fixture.Build();
        await File.WriteAllTextAsync(Path.Combine(fixture.Folder, "diagnostics.txt"), rejected.Output);
        Assert.NotEqual(0, rejected.ExitCode);
        var lines = rejected.Output.Split('\n');
        foreach (var (name, _, diagnostic) in cases.Append(("WrongNamespace", "", "IDE0130")))
            Assert.Contains(lines, line => line.Contains(name + ".cs(", StringComparison.Ordinal) &&
                line.Contains("error " + diagnostic, StringComparison.Ordinal));
        fixture.Complete();
    }
}
