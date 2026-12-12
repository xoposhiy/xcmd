// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal sealed class ShellOutput(RecordedPaths paths, List<ShellCommand> commands, ShellResult result)
{
    private readonly string output = result.Output;
    private readonly GitFileEvidence gitFiles = new(paths, commands, result.Output);
    private static readonly Regex Ansi = new(@"\x1b\[[\d;]*m");
    private static readonly Regex[] LocatedPaths =
    [
        // dotnet restore
        new(@"^\s*Restored (.+?)(?: \(in [^)]+\)\.)?$"),
        // PowerShell Format-List, Python traceback
        new("""^\s*FullName\s*:\s*(.+)$|^\s*File "([^"]+)", line \d+"""),
        // MSBuild and compiler diagnostics
        new(@"^(.*?)\(\d+(?:,\d+)?\): (?:error|warning) "),
        // process and installer reports
        new(@"(?:\bPID \d+:\s*|(?:Installed|Published) (?:to|at):?\s+)(.+)$", RegexOptions.IgnoreCase),
        // key=value logs
        new(@"(?:^|[\s,])file=((?:%\w+%[/\\]|[A-Za-z]:[/\\]|/)[^,\r\n]+?)(?:, \w+=|$)", RegexOptions.IgnoreCase),
        // script status lines and bare file URIs
        new(@"^Ready:\s+((?:\.[/\\]|[A-Za-z]:[/\\]|/).+)$|^\s*(file:///\S+)\s*$")
    ];

    internal void Observe(FileActionEvidence evidence)
    {
        foreach (var command in commands.Where(c => c.Is("git")))
            gitFiles.ObserveArguments(command, result, evidence);
        if (output.Length == 0) return;
        var (git, search, lists, fileList, statusCommand) = Sources(commands);
        if (fileList?.Is("git") == true) { fileList = gitFiles.Listing(fileList); }
        var gitCwd = git == null ? evidence.Directory ?? "" : gitFiles.Directory(git);
        var directoryListing = new DirectoryListing(paths, lists, fileList, gitCwd, evidence);
        var effects = new ShellEffectMessages(commands, output);
        var lines = output.Replace("\r", "").Split('\n');
        foreach (var line in VisibleLines(lines))
        {
            if (line.Trim().Length == 0) { directoryListing.BlankLine(); continue; }
            void Record(string path, FileAction? action, string? directory = null) => evidence.Record(path.Trim(), action, cwd: directory);
            if (SearchLine(line, search, Record) || git != null && gitFiles.Inspect(line, git, statusCommand, Record)) { continue; }
            if (effects.Inspect(line, Record)) { continue; }
            if (MessageLine(line, commands, Record)) { continue; }
            if (lists.Length != 0 || fileList != null) { directoryListing.Inspect(line, commands.Count == 1); }
        }
    }

    private static (ShellCommand? Git, ShellCommand? Search, ShellCommand[] Listings, ShellCommand? FileList, ShellCommand? Status) Sources(
        List<ShellCommand> commands)
    {
        var git = commands.LastOrDefault(c => GitFileEvidence.IsPatchCommand(c) ||
            c.Is("git") && c.Args.Any(arg => arg is "show" or "status"));
        var search = commands.FirstOrDefault(c => SearchCommand.IsSearch(c) && !SearchCommand.ListsPaths(c) && !ShellPipes.Sink(commands, c));
        var lists = commands.Where(c => c.Is("ls", "dir", "gci", "get-childitem")).ToArray();
        var fileList = commands.FirstOrDefault(c => c.Is("glob", "find") || SearchCommand.IsSearch(c) && SearchCommand.ListsPaths(c) || c.Is("git") && c.Args.Contains("ls-files"));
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

    private static bool SearchLine(string line, ShellCommand? search, Action<string, FileAction?, string?> record)
    {
        if (search == null || SearchOutput.MatchPath(line) is not { } path) return false;
        record(path, FileAction.ReadPart, search.Directory);
        return true;
    }

    private static bool MessageLine(string line, List<ShellCommand> commands, Action<string, FileAction?, string?> record)
    {
        if (commands.Any(c => c.Is("git")) && GitFileEvidence.AccessWarningPath(line) is { } inaccessible)
        {
            record(inaccessible, null, null);
            return true;
        }
        foreach (var pattern in LocatedPaths)
        {
            var m = pattern.Match(line);
            var value = m.Groups.Cast<Group>().Skip(1).FirstOrDefault(group => group.Success)?.Value.Trim();
            if (value == null || !RecordedPaths.LooksLikeFile(value)) continue;
            record(value, null, commands.LastOrDefault()?.Directory);
            return true;
        }

        if (commands.Any(c => c.Is("wc")) && Regex.Match(line, @"^\s*\d+\s+([^\s]+)$") is { Success: true } wc && RecordedPaths.LooksLikeFile(wc.Groups[1].Value))
        { record(wc.Groups[1].Value, null, commands.First(c => c.Is("wc")).Directory); return true; }
        if (commands.Any(c => c.Is("get-command")) && Regex.Match(line, @"^\s*(\S+)\s+((?:[A-Za-z]:[/\\]|/).+)$") is { Success: true } executable &&
            string.Equals(executable.Groups[2].Value.Replace('\\', '/').Split('/')[^1], executable.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
        { record(executable.Groups[2].Value, null, null); return true; }
        return false;
    }
}
