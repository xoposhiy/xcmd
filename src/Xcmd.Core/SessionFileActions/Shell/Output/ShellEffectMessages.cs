// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Output;

// Lines in which a build, a script or a browser tool reports a file that it wrote or started.
internal sealed class ShellEffectMessages
{
    private readonly RecordedPaths paths;
    private static readonly Regex BuildOutput = new(@"^\s*[\w.-]+ -> (.+)$");
    private static readonly Regex BuildStart = new(@"(?m)^\s*Determining projects to restore\.\.\.[ \t\r]*$");
    private static readonly Regex Publish = new(@"^\s*Published (.+)$");
    private static readonly Regex Start = new(@"^\s*Started (.+)$");
    private static readonly Regex Download = new("""^\s*- Downloaded file .+? to "([^"]+)"$""");
    private readonly ShellCommand? build;
    private readonly ShellCommand? browser;
    private readonly bool buildScript;

    public ShellEffectMessages(RecordedPaths paths, List<ShellCommand> commands, string output)
    {
        this.paths = paths;
        var sources = OutputSources(commands);
        if (sources is [var source])
        {
            buildScript = RunsScript(source) && BuildStart.IsMatch(output);
            if (RunsBuild(source) || buildScript)
                build = source;
        }
        if (sources.Length > 0 && sources.All(c => c.Is("playwright-cli", "playwright-cli.cmd")))
            browser = sources[^1];
    }

    // Returns false when the line does not report a file.
    public bool TryRecognizeLine(string line, out List<RecognizedFile> files)
    {
        var found = files = [];
        return Match(build, BuildOutput, FileAction.WriteFull) ||
            buildScript && (Match(build, Publish, FileAction.WriteFull) || Match(build, Start, null)) ||
            Match(browser, Download, FileAction.WriteFull);

        bool Match(ShellCommand? command, Regex pattern, FileAction? action)
        {
            if (command == null || pattern.Match(line) is not { Success: true } match)
                return false;
            var path = match.Groups[1].Value.Trim();
            if (!RecordedPaths.LooksLikeFile(path))
                return false;
            if (paths.ToRecognizedFile(path, action, command.Directory) is { } file)
                found.Add(file);
            return true;
        }
    }

    private static ShellCommand[] OutputSources(List<ShellCommand> commands)
    {
        // A shell result merges the output from separate commands, including commands that print old logs.
        return commands.Where((c, i) => !IsAssignment(c) && !c.Is("get-process", "gps", "false", "true", "exit", "throw", "write-error") &&
            !ShellPipes.FiltersPreviousOutput(commands, i)).ToArray();
    }

    private static bool IsAssignment(ShellCommand c) => c.Name.StartsWith('$') && c.Args.FirstOrDefault() == "=";

    private static bool RunsBuild(ShellCommand c) => c.Is("msbuild", "msbuild.exe") ||
        c.Is("dotnet", "dotnet.exe") && c.Args.FirstOrDefault()?.ToLowerInvariant() is "build" or "test" or "publish" or "pack" or "msbuild";

    private static bool RunsScript(ShellCommand c)
    {
        var entry = c.Is("pwsh", "pwsh.exe", "powershell", "powershell.exe") ? c.FindOptionValue("-File") : c.Name;
        return entry?.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) == true;
    }
}
