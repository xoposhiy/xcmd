// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Commands;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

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
        var directoryListing = new DirectoryListing(paths, lists, fileList, gitCwd);
        var effects = new ShellEffectMessages(paths, commands, output);
        var lines = output.Replace("\r", "").Split('\n');
        foreach (var line in VisibleLines(lines))
        {
            if (line.Trim().Length == 0) { directoryListing.EndBlock(); continue; }
            // The first recognizer that knows the kind of line owns the line.
            if (TryRecognizeSearchLine(line, search, out var found) ||
                git != null && gitFiles.TryRecognizeLine(line, git, statusCommand, out found) ||
                effects.TryRecognizeLine(line, out found) ||
                TryRecognizeMessageLine(line, out found))
                files.AddRange(found);
            else if (lists.Length != 0 || fileList != null)
                files.AddRange(directoryListing.RecognizeLine(line, commands.Count == 1));
        }
        return files;
    }

    private List<RecognizedFile> Mention(string path, string? directory) =>
        paths.ToRecognizedFile(path.Trim(), null, directory) is { } file ? [file] : [];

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

    // Returns false when the line is not a match line of the search command.
    private bool TryRecognizeSearchLine(string line, ShellCommand? search, out List<RecognizedFile> found)
    {
        found = [];
        if (search == null || SearchMatchLine.FindPath(line) is not { } path) return false;
        if (paths.ToRecognizedFile(path.Trim(), FileAction.ReadPart, search.Directory) is { } file) found.Add(file);
        return true;
    }

    // Returns false when the line is not a warning, diagnostic or report line that names a file.
    private bool TryRecognizeMessageLine(string line, out List<RecognizedFile> found)
    {
        found = [];
        if (commands.Any(c => c.Is("git")) && GitFileActions.FindAccessWarningPath(line) is { } inaccessible)
        {
            found = Mention(inaccessible, null);
            return true;
        }
        foreach (var pattern in LocatedPaths)
        {
            var m = pattern.Match(line);
            var value = m.Groups.Cast<Group>().Skip(1).FirstOrDefault(group => group.Success)?.Value.Trim();
            if (value == null || !RecordedPaths.LooksLikeFile(value)) continue;
            found = Mention(value, commands.LastOrDefault()?.Directory);
            return true;
        }

        if (commands.Any(c => c.Is("wc")) && Regex.Match(line, @"^\s*\d+\s+([^\s]+)$") is { Success: true } wc && RecordedPaths.LooksLikeFile(wc.Groups[1].Value))
        { found = Mention(wc.Groups[1].Value, commands.First(c => c.Is("wc")).Directory); return true; }
        if (commands.Any(c => c.Is("get-command")) && Regex.Match(line, @"^\s*(\S+)\s+((?:[A-Za-z]:[/\\]|/).+)$") is { Success: true } executable &&
            string.Equals(executable.Groups[2].Value.Replace('\\', '/').Split('/')[^1], executable.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
        { found = Mention(executable.Groups[2].Value, null); return true; }
        return false;
    }
}
