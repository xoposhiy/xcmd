// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Shell.Output;

// Output lines that name files: search matches, Git patches and status, listings, build messages and tool reports.
internal sealed class ShellOutput(RecordedPaths paths, List<ShellCommand> commands, ShellResult result)
{
    private readonly string output = result.Output;
    private readonly GitFileActions gitFiles = new(paths, commands, result.Output);
    private readonly List<RecognizedFile> files = [];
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

    public List<RecognizedFile> Recognize()
    {
        foreach (var command in commands.Where(c => c.Is("git")))
            files.AddRange(gitFiles.RecognizeShowArguments(command, result));
        if (output.Length == 0) return files;
        var (git, search, lists, fileList, statusCommand) = FindSourceCommands(commands);
        if (fileList?.Is("git") == true) { fileList = gitFiles.WithListingDirectory(fileList); }
        var gitCwd = git == null ? paths.WorkingDirectory : gitFiles.WorkingDirectory(git);
        var directoryListing = new DirectoryListing(paths, lists, fileList, gitCwd, Record);
        var effects = new ShellEffectMessages(commands, output);
        var lines = output.Replace("\r", "").Split('\n');
        foreach (var line in VisibleLines(lines))
        {
            if (line.Trim().Length == 0) { directoryListing.EndBlock(); continue; }
            if (RecognizeSearchLine(line, search, Record) || git != null && gitFiles.RecognizeLine(line, git, statusCommand, Record)) { continue; }
            if (effects.RecognizeLine(line, Record)) { continue; }
            if (RecognizeMessageLine(line, commands, Record)) { continue; }
            if (lists.Length != 0 || fileList != null) { directoryListing.RecognizeLine(line, commands.Count == 1); }
        }
        return files;
    }

    private void Record(string path, FileAction? action, string? directory)
    {
        if (paths.ToRecognizedFile(path.Trim(), action, directory) is { } file) files.Add(file);
    }

    private static (ShellCommand? Git, ShellCommand? Search, ShellCommand[] Listings, ShellCommand? FileList, ShellCommand? Status) FindSourceCommands(
        List<ShellCommand> commands)
    {
        var git = commands.LastOrDefault(c => GitFileActions.IsPatchCommand(c) ||
            c.Is("git") && c.Args.Any(arg => arg is "show" or "status"));
        var search = commands.FirstOrDefault(c => SearchCommand.IsSearch(c) && !SearchCommand.ListsPaths(c) && !ShellPipes.HidesOutput(commands, c));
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

    private static bool RecognizeSearchLine(string line, ShellCommand? search, Action<string, FileAction?, string?> record)
    {
        if (search == null || SearchMatchLine.FindPath(line) is not { } path) return false;
        record(path, FileAction.ReadPart, search.Directory);
        return true;
    }

    private static bool RecognizeMessageLine(string line, List<ShellCommand> commands, Action<string, FileAction?, string?> record)
    {
        if (commands.Any(c => c.Is("git")) && GitFileActions.FindAccessWarningPath(line) is { } inaccessible)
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
