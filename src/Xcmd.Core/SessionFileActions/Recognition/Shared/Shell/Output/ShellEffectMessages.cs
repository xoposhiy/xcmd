// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal sealed class ShellEffectMessages
{
    private static readonly Regex BuildOutput = new(@"^\s*[\w.-]+ -> (.+)$");
    private static readonly Regex BuildStart = new(@"(?m)^\s*Determining projects to restore\.\.\.[ \t\r]*$");
    private static readonly Regex Publish = new(@"^\s*Published (.+)$");
    private static readonly Regex Start = new(@"^\s*Started (.+)$");
    private static readonly Regex Download = new("""^\s*- Downloaded file .+? to "([^"]+)"$""");
    private readonly ShellCommand? build;
    private readonly ShellCommand? browser;
    private readonly bool buildScript;

    internal ShellEffectMessages(List<ShellCommand> commands, string output)
    {
        var sources = OutputSources(commands);
        if (sources is [var source])
        {
            buildScript = RunsScript(source) && BuildStart.IsMatch(output);
            if (RunsBuild(source) || buildScript) build = source;
        }
        if (sources.Length > 0 && sources.All(c => c.Is("playwright-cli", "playwright-cli.cmd")))
            browser = sources[^1];
    }

    internal bool Inspect(string line, Action<string, FileAction?, string?> add)
    {
        return Record(build, BuildOutput, FileAction.WriteFull) ||
            buildScript && (Record(build, Publish, FileAction.WriteFull) || Record(build, Start, null)) ||
            Record(browser, Download, FileAction.WriteFull);

        bool Record(ShellCommand? command, Regex pattern, FileAction? action)
        {
            if (command == null || pattern.Match(line) is not { Success: true } match) return false;
            var path = match.Groups[1].Value.Trim();
            if (!RecordedPaths.LooksLikeFile(path)) return false;
            add(path, action, command.Directory);
            return true;
        }
    }

    private static ShellCommand[] OutputSources(List<ShellCommand> commands)
    {
        // A shell result merges the output from separate commands, including commands that print old logs.
        return commands.Where((c, i) => !IsAssignment(c) && !c.Is("get-process", "gps", "false", "true", "exit", "throw", "write-error") &&
            !(i > 0 && commands[i - 1].Separator == "|" && IsOutputFilter(c))).ToArray();
    }

    private static bool IsAssignment(ShellCommand c) => c.Name.StartsWith('$') && c.Args.FirstOrDefault() == "=";

    internal static bool IsOutputFilter(ShellCommand c) =>
        c.Is("out-string") || c.Is("select-object") && !c.Args.Contains("-InputObject", StringComparer.OrdinalIgnoreCase) ||
        c.Is("foreach-object", "%") && c.Args is [var value] && value.Equals("Line", StringComparison.OrdinalIgnoreCase) ||
        c.Is("sed") && c.Args is ["-n", var range] && Regex.IsMatch(range, @"^[\d,$]+p$") ||
        c.Is("cut") && c.Args is [var columns] && Regex.IsMatch(columns, @"^-c[\d,-]+$") ||
        c.Is("head", "tail") && HasOnlyLineLimit(c.Args);

    private static bool HasOnlyLineLimit(string[] args) =>
        args is [] || args is ["-n" or "--lines", var count] && int.TryParse(count, out _) ||
        args is [var limit] && limit.StartsWith('-') && int.TryParse(limit, out _);

    private static bool RunsBuild(ShellCommand c) => c.Is("msbuild", "msbuild.exe") ||
        c.Is("dotnet", "dotnet.exe") && c.Args.FirstOrDefault()?.ToLowerInvariant() is "build" or "test" or "publish" or "pack" or "msbuild";

    private static bool RunsScript(ShellCommand c)
    {
        var entry = c.Is("pwsh", "pwsh.exe", "powershell", "powershell.exe") ? c.After("-File") : c.Name;
        return entry?.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) == true;
    }
}
