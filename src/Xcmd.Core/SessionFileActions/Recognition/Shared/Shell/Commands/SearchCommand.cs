// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

// rg, grep and Select-String with explicit file operands.
internal sealed class SearchCommand(List<ShellCommand> commands, ShellCommand command, ShellResult result, FileActionEvidence evidence)
{
    private const int MaxPatternLength = 512;
    private static readonly Regex NumberedMatch = new(@"^\s*\d+[:-](.*)");
    private static readonly Regex SearchDiagnostic = new(@"^(?:rg|grep|Select-String):", RegexOptions.IgnoreCase);

    internal static bool IsSearch(ShellCommand c) => c.Is("rg", "grep", "select-string", "sls");

    internal static bool ListsPaths(ShellCommand c) => c.Args.Any(arg => arg is "--files" or "-l" or "-L" or "--files-with-matches" or
        "--files-without-match" or "-c" or "--count" or "--count-matches" ||
        arg.Length > 2 && arg[0] == '-' && arg[1] != '-' && arg.Skip(1).All(char.IsAsciiLetter) &&
            (arg.Contains('l') || arg.Contains('c')));

    internal void Observe()
    {
        var c = command;
        if (c.Args.Contains("--files")) return;
        var positional = CommandArguments.Values(c).ToArray();
        var namedPattern = c.After("-e", "--regexp", "-Pattern");
        var pattern = namedPattern ?? positional.FirstOrDefault();
        var files = positional.Skip(namedPattern == null ? 1 : 0)
            .Where(path => RecordedPaths.LooksLikeFile(path) || CommandArguments.IsExplicitPath(path)).ToArray();
        foreach (var file in files)
        {
            var hit = files.Length == 1 && !ListsPaths(c) && !result.DiagnosticOnly &&
                DeliveredSearch(file, pattern);
            evidence.Record(file, hit ? FileAction.ReadPart : null, c.Directory);
        }
    }

    private bool DeliveredSearch(string file, string? pattern)
    {
        if (string.IsNullOrEmpty(pattern) || !ShellSyntax.Visible(result.Output) || ShellPipes.Sink(commands, command)) return false;
        var lines = result.Output.Split('\n').Select(line => line.TrimEnd('\r'))
            .Where(line => SearchOutput.MatchPath(line) == null && !SearchDiagnostic.IsMatch(line)).ToArray();
        var ownOutput = OwnsOutput();
        if (ownOutput && commands.Count(IsSearch) == 1 && lines.Any(line => NumberedMatch.IsMatch(line))) return true;
        var matcher = Matcher(command, pattern);
        if (matcher == null) return false;
        var allowBare = ownOutput || ReadsSameFile(file);
        return lines.Any(line => IsHit(line, matcher, allowBare));
    }

    // Other commands in the call print nothing, or their output is not shown.
    private bool OwnsOutput() => commands.Where((_, index) => !ShellPipes.FiltersPreviousOutput(commands, index)).All(c =>
        c == command || ShellPipes.Sink(commands, c) || c.Is("true", "false", "wait", "set-content", "add-content", "out-file", "mkdir", "chmod"));

    private bool ReadsSameFile(string file)
    {
        if (evidence.Paths.Absolute(file, command.Directory) is not { } target) return false;
        return commands.Where(ReadCommands.IsRead).Any(read => ReadCommands.Targets(read).Any(path =>
            evidence.Paths.Comparer.Equals(evidence.Paths.Absolute(path, read.Directory), target)));
    }

    private static Regex? Matcher(ShellCommand c, string pattern)
    {
        var expression = Expression(c, pattern);
        if (expression.Length > MaxPatternLength) return null;
        var ignoreCase = c.Args.Contains("--ignore-case") || HasFlag(c, 'i') ||
            c.Is("select-string", "sls") && !c.Args.Contains("-CaseSensitive", StringComparer.OrdinalIgnoreCase);
        var options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
        if (ignoreCase) options |= RegexOptions.IgnoreCase;
        try { return new Regex(expression, options); }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    private static string Expression(ShellCommand c, string pattern)
    {
        var literal = HasFlag(c, 'F') || c.Args.Contains("--fixed-strings") ||
            c.Args.Contains("-SimpleMatch", StringComparer.OrdinalIgnoreCase);
        if (literal) return Regex.Escape(pattern);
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
            if (value.Length == 1) return "\\" + value;
            return value.Length == 2 && value[0] == '\\' && "(){}+?|".Contains(value[1]) ? value[1..] : value;
        });

    private static bool IsHit(string line, Regex matcher, bool allowBare)
    {
        var numbered = NumberedMatch.Match(line);
        return numbered.Success ? matcher.IsMatch(numbered.Groups[1].Value) :
            allowBare && line.Length > 0 && matcher.IsMatch(line);
    }
}
