// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Commands;

// rg, grep and Select-String with explicit file operands.
internal sealed class SearchCommand(List<ShellCommand> commands, ShellCommand command, ShellResult result, RecordedPaths paths)
{
    private const int MaxPatternLength = 512;
    private static readonly Regex NumberedMatch = new(@"^\s*\d+[:-](.*)");
    private static readonly Regex SearchDiagnostic = new(@"^(?:rg|grep|Select-String):", RegexOptions.IgnoreCase);

    public static bool IsSearch(ShellCommand c) => c.Is("rg", "grep", "select-string", "sls");

    public static bool ListsPaths(ShellCommand c) => c.Args.Any(arg => arg is "--files" or "-l" or "-L" or "--files-with-matches" or
        "--files-without-match" or "-c" or "--count" or "--count-matches" ||
        arg.Length > 2 && arg[0] == '-' && arg[1] != '-' && arg.Skip(1).All(char.IsAsciiLetter) &&
            (arg.Contains('l') || arg.Contains('c')));

    // Returns null when the line text cannot show the answer: the search inverts, replaces or reads its patterns,
    // has several patterns, or uses a pattern that .NET cannot run.
    public static bool? MatchesPattern(ShellCommand c, string text)
    {
        var pattern = c.FindOptionValue("-e", "--regexp", "-Pattern") ?? CommandArguments.PositionalValues(c).FirstOrDefault();
        if (ChangesMatches(c) || pattern == null || c.Is("select-string", "sls") && pattern.Contains(','))
            return null;
        return Matcher(c, pattern)?.IsMatch(text);
    }

    private static bool ChangesMatches(ShellCommand c) =>
        c.Args.Any(arg => arg is "--invert-match" or "--files" or "--file" or "--replace" or "--multiline" ||
            arg.Equals("-NotMatch", StringComparison.OrdinalIgnoreCase)) ||
        HasFlag(c, 'v') || HasFlag(c, 'f') || HasFlag(c, 'U') || c.Is("rg") && HasFlag(c, 'r') ||
        c.Args.Count(arg => arg is "-e" or "--regexp") > 1;

    public List<RecognizedFile> Recognize()
    {
        var recognized = new List<RecognizedFile>();
        var c = command;
        if (c.Args.Contains("--files"))
            return recognized;
        var positional = CommandArguments.PositionalValues(c).ToArray();
        var namedPattern = c.FindOptionValue("-e", "--regexp", "-Pattern");
        var pattern = namedPattern ?? positional.FirstOrDefault();
        var files = positional.Skip(namedPattern == null ? 1 : 0)
            .Where(path => RecordedPaths.LooksLikeFile(path) || CommandArguments.IsExplicitPath(path)).ToArray();
        foreach (var file in files)
        {
            var hit = files.Length == 1 && !ListsPaths(c) && !result.DiagnosticOnly &&
                OutputShowsMatches(file, pattern);
            if (paths.ToRecognizedFile(file, hit ? FileAction.ReadPart : null, c.Directory) is { } found)
                recognized.Add(found);
        }
        return recognized;
    }

    // The output shows lines that the pattern matches in the file.
    private bool OutputShowsMatches(string file, string? pattern)
    {
        if (string.IsNullOrEmpty(pattern) || !ShellSyntax.HasOutput(result.Output) || ShellPipes.HidesOutput(commands, command))
            return false;
        var lines = result.Output.Split('\n').Select(line => line.TrimEnd('\r'))
            .Where(line => SearchMatchLine.FindPath(line) == null && !SearchDiagnostic.IsMatch(line)).ToArray();
        var ownOutput = OwnsOutput();
        if (ownOutput && commands.Count(IsSearch) == 1 && lines.Any(line => NumberedMatch.IsMatch(line)))
            return true;
        var matcher = Matcher(command, pattern);
        if (matcher == null)
            return false;
        var allowBare = ownOutput || ReadsSameFile(file);
        return lines.Any(line => IsHit(line, matcher, allowBare));
    }

    // Other commands in the call print nothing, or their output is not shown.
    private bool OwnsOutput() => commands.Where((_, index) => !ShellPipes.FiltersPreviousOutput(commands, index)).All(c =>
        c == command || ShellPipes.HidesOutput(commands, c) || c.Is("true", "false", "wait", "set-content", "add-content", "out-file", "mkdir", "chmod"));

    private bool ReadsSameFile(string file)
    {
        if (paths.Resolve(file, command.Directory) is not { } target)
            return false;
        return commands.Where(ReadCommands.IsRead).Any(read => ReadCommands.ReadTargets(read).Any(path =>
            paths.Comparer.Equals(paths.Resolve(path, read.Directory), target)));
    }

    private static Regex? Matcher(ShellCommand c, string pattern)
    {
        var expression = Expression(c, pattern);
        if (expression.Length > MaxPatternLength)
            return null;
        var ignoreCase = c.Args.Contains("--ignore-case") || c.Args.Contains("--smart-case") || HasFlag(c, 'i') || HasFlag(c, 'S') ||
            c.Is("select-string", "sls") && !c.Args.Contains("-CaseSensitive", StringComparer.OrdinalIgnoreCase);
        var options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
        if (ignoreCase)
            options |= RegexOptions.IgnoreCase;
        try
        {
            return new Regex(expression, options);
        }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    private static string Expression(ShellCommand c, string pattern)
    {
        var literal = HasFlag(c, 'F') || c.Args.Contains("--fixed-strings") ||
            c.Args.Contains("-SimpleMatch", StringComparer.OrdinalIgnoreCase);
        if (literal)
            return Regex.Escape(pattern);
        var basic = c.Is("grep") && !HasFlag(c, 'E') && !HasFlag(c, 'P') &&
            !c.Args.Contains("--extended-regexp") && !c.Args.Contains("--perl-regexp");
        return basic ? BasicPattern(pattern) : pattern;
    }

    private static bool HasFlag(ShellCommand c, char flag) => c.Is("rg", "grep") &&
        c.Args.TakeWhile(arg => arg != "--").Any(arg => arg.Length > 1 && arg[0] == '-' &&
            arg.Skip(1).All(char.IsAsciiLetter) && arg.Contains(flag));

    // Converts a grep basic regular expression to .NET syntax.
    private static string BasicPattern(string pattern) => Regex.Replace(pattern,
        """\[(?:\\.|[^\]\\])*\]|\\.|[(){}+?|]""", match =>
        {
            var value = match.Value;
            if (value.Length == 1)
                return "\\" + value;
            return value.Length == 2 && value[0] == '\\' && "(){}+?|".Contains(value[1]) ? value[1..] : value;
        });

    private static bool IsHit(string line, Regex matcher, bool allowBare)
    {
        var numbered = NumberedMatch.Match(line);
        return numbered.Success ? matcher.IsMatch(numbered.Groups[1].Value) :
            allowBare && line.Length > 0 && matcher.IsMatch(line);
    }
}
