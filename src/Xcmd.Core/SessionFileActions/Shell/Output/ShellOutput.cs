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
        AddGitShowFiles();
        if (output.Length == 0)
            return files;
        RecognizeOutput();
        return files;
    }

    private void AddGitShowFiles()
    {
        foreach (var command in commands.Where(c => c.Is("git")))
            files.AddRange(gitFiles.RecognizeShowArguments(command, result));
    }

    private void RecognizeOutput()
    {
        var (git, searches, lists, fileList, statusCommand) = FindSourceCommands(commands);
        if (fileList?.Is("git") == true)
        {
            fileList = gitFiles.WithListingDirectory(fileList);
        }
        var gitCwd = git == null ? paths.WorkingDirectory : gitFiles.WorkingDirectory(git);
        var directoryListing = new DirectoryListing(paths, lists, fileList, gitCwd);
        var effects = new ShellEffectMessages(paths, commands, output);
        var lines = output.Replace("\r", "").Split('\n');
        foreach (var line in VisibleLines(lines))
        {
            if (line.Trim().Length == 0)
            {
                directoryListing.EndBlock();
                continue;
            }
            // The first recognizer that knows the kind of line owns the line.
            if (TryRecognizeSearchLine(line, searches, out var found) ||
                git != null && gitFiles.TryRecognizeLine(line, git, statusCommand, out found) ||
                effects.TryRecognizeLine(line, out found) ||
                TryRecognizeMessageLine(line, out found))
                files.AddRange(found);
            else if (lists.Length != 0 || fileList != null)
                files.AddRange(directoryListing.RecognizeLine(line, commands.Count == 1));
        }
    }

    private List<RecognizedFile> Mention(string path, string? directory) =>
        paths.ToRecognizedFile(path.Trim(), null, directory) is { } file ? [file] : [];

    private static (ShellCommand? Git, ShellCommand[] Searches, ShellCommand[] Listings, ShellCommand? FileList, ShellCommand? Status) FindSourceCommands(
        List<ShellCommand> commands)
    {
        var git = commands.LastOrDefault(c => GitFileActions.IsPatchCommand(c) ||
            c.Is("git") && c.Args.Any(arg => arg is "show" or "status"));
        var searches = commands.Where(c => SearchCommand.IsSearch(c) && !SearchCommand.ListsPaths(c) && !ShellPipes.HidesOutput(commands, c)).ToArray();
        var lists = commands.Where(c => c.Is("ls", "dir", "gci", "get-childitem")).ToArray();
        var fileList = commands.FirstOrDefault(c => c.Is("glob", "find") || SearchCommand.IsSearch(c) && SearchCommand.ListsPaths(c) || c.Is("git") && c.Args.Contains("ls-files"));
        var statusCommand = commands.FirstOrDefault(c => c.Is("git") && c.Args.Contains("status"));
        return (git, searches, lists, fileList, statusCommand);
    }

    private static IEnumerable<string> VisibleLines(string[] lines)
    {
        var gap = false;

        foreach (var raw in lines)
        {
            var line = Ansi.Replace(raw, "").TrimEnd();
            var name = line.Trim();
            if (name is "[...]" or "...")
            {
                gap = true;
                continue;
            }
            if (gap)
            {
                gap = false;
                if (!Regex.IsMatch(line, @"^(?:[ MADRCU?!]{2} |\s+\S|diff --|warning:|[A-Za-z]:[\\/])"))
                    continue;
            }
            yield return line;
        }
    }

    // Returns false when the line is not a match line of the search command.
    private bool TryRecognizeSearchLine(string line, ShellCommand[] searches, out List<RecognizedFile> found)
    {
        found = [];
        if (searches.Length == 0 || SearchMatchLine.Find(line) is not { } match)
            return false;
        var path = match.Path.Trim();
        var printed = WithoutDotPrefix(path);
        // Another command printed the line when no search has the path among its operands or the pattern does not match the text,
        // for example the report line `ERROR Namespace Xcmd.Core: 3017 lines`.
        var sources = searches.Where(search => MatchingOperandLength(search, printed) >= 0 && CanPrintText(search, match, line)).ToArray();
        if (sources.Length == 0)
            return false;
        var source = sources.Select(search => search.Directory).Distinct().Count() == 1
            ? sources[0]
            : sources.MaxBy(search => MatchingOperandLength(search, printed))!;
        if (paths.ToRecognizedFile(path, FileAction.ReadPart, source.Directory) is { } file)
            found.Add(file);
        return true;
    }

    // Returns the length of the longest path operand that starts the printed path, or -1 when no operand starts it.
    // When searches run in different folders, the search with the longest such operand printed the line.
    private static int MatchingOperandLength(ShellCommand search, string printed)
    {
        // Select-String prints paths relative to the current folder, whatever form its operands have.
        if (search.Is("select-string", "sls"))
            return 0;
        var patternIsOperand = search.FindOptionValue("-e", "--regexp", "-Pattern") == null;
        var operands = CommandArguments.PositionalValues(search).Skip(patternIsOperand ? 1 : 0).Select(WithoutDotPrefix).ToArray();
        // A search without path operands searches its working directory or its input.
        if (operands.Length == 0 || operands.Any(IsPattern))
            return 0;
        return operands.Where(operand => operand.Length == 0 || printed.Equals(operand, StringComparison.OrdinalIgnoreCase) ||
                printed.StartsWith(operand + "/", StringComparison.OrdinalIgnoreCase))
            .Select(operand => operand.Length).DefaultIfEmpty(-1).Max();
    }

    // The shell or the search expands such an operand, so the printed path does not start with it.
    private static bool IsPattern(string operand) => operand.IndexOfAny(['*', '?', '[', '{', '$', '~', '%']) >= 0;

    // A search that reads the pipe matches its pattern against the whole line, which can include a path printed by an earlier command.
    private bool CanPrintText(ShellCommand search, SearchMatch match, string line)
    {
        var index = commands.IndexOf(search);
        var readsPipe = index > 0 && commands[index - 1].Separator == "|";
        return match.IsContext || !ShowsSearchText(search) || SearchCommand.MatchesPattern(search, readsPipe ? line : match.Text) != false;
    }

    // The pipe stages after the search keep the text of each line, so the printed text still matches the pattern.
    private bool ShowsSearchText(ShellCommand search)
    {
        for (var index = commands.IndexOf(search); index >= 0 && index + 1 < commands.Count && commands[index].Separator == "|"; index++)
            if (!commands[index + 1].Is("head", "tail", "sort", "uniq", "grep", "rg", "select-string", "sls", "findstr", "select-object", "out-string", "tee", "more", "less"))
                return false;
        return true;
    }

    private static string WithoutDotPrefix(string value)
    {
        var name = value.Replace('\\', '/').TrimEnd('/');
        return name == "." ? "" : name.StartsWith("./", StringComparison.Ordinal) ? name[2..] : name;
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
            if (value == null || !RecordedPaths.LooksLikeFile(value))
                continue;
            found = Mention(value, commands.LastOrDefault()?.Directory);
            return true;
        }

        if (commands.Any(c => c.Is("wc")) && Regex.Match(line, @"^\s*\d+\s+([^\s]+)$") is { Success: true } wc && RecordedPaths.LooksLikeFile(wc.Groups[1].Value))
        {
            found = Mention(wc.Groups[1].Value, commands.First(c => c.Is("wc")).Directory);
            return true;
        }
        if (commands.Any(c => c.Is("get-command")) && Regex.Match(line, @"^\s*(\S+)\s+((?:[A-Za-z]:[/\\]|/).+)$") is { Success: true } executable &&
            string.Equals(executable.Groups[2].Value.Replace('\\', '/').Split('/')[^1], executable.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
        {
            found = Mention(executable.Groups[2].Value, null);
            return true;
        }
        return false;
    }
}
