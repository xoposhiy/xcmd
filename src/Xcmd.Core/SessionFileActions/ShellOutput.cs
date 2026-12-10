// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

internal sealed class ShellOutput(RecordedPaths paths, string? gitRoot)
{
    private readonly GitFileEvidence gitFiles = new(paths, gitRoot);
    private static readonly Regex SearchHit = new(@"^((?:[A-Za-z]:)?[^:\r\n]+?)(?::\d+(?::\d+)?[:-]|-\d+-)");
    private static readonly Regex Ansi = new(@"\x1b\[[\d;]*m");
    private static readonly Regex PowerShellDiagnostic = new(
        @"\A\s*(?<source>[\w-]+):[ \t]*\r?\n[ \t]*Line[ \t]*\|[ \t]*\r?\n[ \t]*\d+[ \t]*\|[^\r\n]*" +
        @"(?:\r?\n[ \t]*(?:\d+[ \t]*)?\|[^\r\n]*)+\s*\z");
    private static readonly Regex[] LocatedPaths =
    [
        new(@"^\s*Restored (.+?)(?: \(in [^)]+\)\.)?$"),
        new("""^\s*FullName\s*:\s*(.+)$|^\s*File "([^"]+)", line \d+"""),
        new(@"^(.*?)\(\d+(?:,\d+)?\): (?:error|warning) "),
        new(@"(?:\bPID \d+:\s*|(?:Installed|Published) (?:to|at):?\s+)(.+)$", RegexOptions.IgnoreCase),
        new(@"(?:^|[\s,])file=((?:%\w+%[/\\]|[A-Za-z]:[/\\]|/)[^,\r\n]+?)(?:, \w+=|$)", RegexOptions.IgnoreCase),
        new(@"^Ready:\s+((?:\.[/\\]|[A-Za-z]:[/\\]|/).+)$|^\s*(file:///\S+)\s*$")
    ];

    internal static string? PowerShellDiagnosticSource(string output)
    {
        var match = PowerShellDiagnostic.Match(Ansi.Replace(output, ""));
        return match.Success ? match.Groups["source"].Value : null;
    }

    internal void Observe(List<ShellCommand> commands, FileActionCall call, FileEvidence evidence)
    {
        if (call.Output.Length == 0) { return; }
        var (git, search, lists, fileList, statusCommand) = Sources(commands);
        if (fileList?.Is("git") == true) { fileList = gitFiles.Listing(fileList); }
        var gitCwd = git == null ? evidence.Directory : gitFiles.Directory(git);
        if (git != null && commands.Count == 1 && call.Succeeded) { gitFiles.Remember(git, call.Output); }
        var directoryListing = new DirectoryListing(paths, lists, fileList, git != null, gitCwd, evidence);
        var effects = new ShellEffectMessages(commands, call.Output);
        var lines = call.Output.Replace("\r", "").Split('\n');
        foreach (var line in VisibleLines(lines))
        {
            if (line.Trim().Length == 0) { directoryListing.BlankLine(); continue; }
            void Add(string path, FileAction action, string? directory = null) => evidence.Record(path.Trim(), action, cwd: directory);
            if (SearchLine(line, search, Add) || git != null && gitFiles.Inspect(line, git, statusCommand, Add)) { continue; }
            if (effects.Inspect(line, Add)) { continue; }
            if (MessageLine(line, commands, Add)) { continue; }
            if (lists.Length != 0 || fileList != null || git != null || search != null) { directoryListing.Inspect(line, commands.Count == 1); }
        }
        directoryListing.Finish(call, lines);
    }

    private static (ShellCommand? Git, ShellCommand? Search, ShellCommand[] Listings, ShellCommand? FileList, ShellCommand? Status) Sources(List<ShellCommand> commands)
    {
        var git = commands.LastOrDefault(c => c.Is("git"));
        var search = commands.FirstOrDefault(c => c.Is("rg", "grep", "select-string", "sls"));
        var lists = commands.Where(c => c.Is("ls", "dir", "gci", "get-childitem")).ToArray();
        var fileList = commands.FirstOrDefault(c => c.Is("glob", "find") || c.Is("rg", "grep") && c.Args.Intersect(["--files", "-l", "--files-with-matches"]).Any() || c.Is("git") && c.Args.Contains("ls-files"));
        var statusCommand = commands.FirstOrDefault(c => c.Is("git") && c.Args.Contains("status"));
        return (git, search, lists, fileList, statusCommand);
    }

    private static IEnumerable<string> VisibleLines(string[] lines)
    {
        var gap = false;

        foreach (var raw in lines)
        {
            var line = Ansi.Replace(raw, "").TrimEnd();
            var name = line.Trim();
            if (name is "[...]" or "...") { gap = true; continue; }
            if (gap) { gap = false; if (!Regex.IsMatch(line, @"^(?:[ MADRCU?!]{2} |\s+\S|diff --|warning:|[A-Za-z]:[\\/])")) continue; }
            yield return line;
        }
    }

    private static bool SearchLine(string line, ShellCommand? search, Action<string, FileAction, string?> add)
    {
        var hit = SearchHit.Match(line);
        if (search == null || !hit.Success || !ShellSyntax.FileLike(hit.Groups[1].Value)) return false;
        add(hit.Groups[1].Value, FileAction.Read, search.Directory);
        return true;
    }

    private static bool MessageLine(string line, List<ShellCommand> commands, Action<string, FileAction, string?> add)
    {
        foreach (var pattern in LocatedPaths)
        {
            var m = pattern.Match(line);
            var value = m.Groups.Cast<Group>().Skip(1).FirstOrDefault(group => group.Success)?.Value.Trim();
            if (value == null || !ShellSyntax.FileLike(value)) continue;
            add(value, FileAction.Locate, commands.LastOrDefault()?.Directory);
            return true;
        }

        if (commands.Any(c => c.Is("wc")) && Regex.Match(line, @"^\s*\d+\s+([^\s]+)$") is { Success: true } wc && ShellSyntax.FileLike(wc.Groups[1].Value))
        { add(wc.Groups[1].Value, FileAction.Locate, commands.First(c => c.Is("wc")).Directory); return true; }
        if (commands.Any(c => c.Is("get-command")) && Regex.Match(line, @"^\s*(\S+)\s+((?:[A-Za-z]:[/\\]|/).+)$") is { Success: true } executable &&
            string.Equals(executable.Groups[2].Value.Replace('\\', '/').Split('/')[^1], executable.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
        { add(executable.Groups[2].Value, FileAction.Locate, null); return true; }
        return false;
    }
}
