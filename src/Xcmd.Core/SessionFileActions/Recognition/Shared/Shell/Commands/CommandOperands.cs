// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal sealed class CommandOperands(ShellCommand command, ShellResult result, FileActionEvidence evidence)
{
    private static readonly Regex Redirect = new(@"^\d?>>?$");
    private static readonly Regex NumberedMatch = new(@"^\s*\d+[:-](.*)");
    private static readonly Regex SearchDiagnostic = new(@"^(?:rg|grep|Select-String):", RegexOptions.IgnoreCase);
    private static readonly HashSet<string> OptionsWithValue = new(StringComparer.OrdinalIgnoreCase)
    {
        "-encoding", "-totalcount", "-tail", "-delimiter", "-readcount", "-head",
        "--lines", "--bytes", "-e", "--regexp", "-itemtype", "-pattern",
        "-erroraction", "-warningaction", "-informationaction", "-progressaction", "-pathtype",
        "-errorvariable", "-warningvariable", "-informationvariable", "-outvariable",
        "-value", "-filter", "-include", "-exclude"
    };

    internal static bool IsRead(ShellCommand c) => c.Is("cat", "gc", "get-content", "type", "head", "tail", "more", "bat", "sed");
    internal static bool IsSearch(ShellCommand c) => c.Is("rg", "grep", "select-string", "sls");
    internal static bool ListsSearchPaths(ShellCommand c) => c.Args.Any(arg => arg is "--files" or "-l" or "-L" or "--files-with-matches" or
        "--files-without-match" or "-c" or "--count" or "--count-matches" ||
        arg.Length > 2 && arg[0] == '-' && arg[1] != '-' && arg.Skip(1).All(char.IsAsciiLetter) &&
            (arg.Contains('l') || arg.Contains('c')));

    internal static IEnumerable<string> ReadTargets(ShellCommand c, PowerShellPaths? variables = null) =>
        Operands(c, variables).Where(path => c.Is("cat", "gc", "get-content", "type") || RecordedPaths.LooksLikeFile(path) || Explicit(path));

    internal static bool WholeRead(ShellCommand c) => c.Is("cat", "gc", "get-content", "type") &&
        !c.Args.Intersect(["-head", "-totalcount", "-tail", "-first", "-last"], StringComparer.OrdinalIgnoreCase).Any();

    internal void Observe(PowerShellPaths variables)
    {
        var c = command;
        var operands = Operands(c, variables).ToArray();
        if (IsRead(c)) Read(c, operands);
        else if (IsSearch(c)) Search(c);
        else if (c.Is("set-content", "add-content", "out-file", "tee", "new-item")) Write(c, operands);
        else if (c.Is("cp", "copy", "copy-item", "mv", "move", "move-item", "rename-item", "rm", "del", "remove-item", "touch",
            "get-item", "test-path", "get-filehash", "wc", "source", "."))
        {
            foreach (var path in operands) Add(path);
        }
        else if (c.Is("python", "python3", "py", "node", "bash", "sh", "pwsh", "powershell", "dotnet", "ruby", "perl"))
        {
            if (!c.Args.Intersect(["-c", "-Command", "-m", "-", "-e", "--eval"], StringComparer.OrdinalIgnoreCase).Any())
                foreach (var path in operands.Where(p => RecordedPaths.LooksLikeFile(p) || Explicit(p))) Add(path);
        }
        else if (!c.Is("git", "echo", "write-output", "printf") && !c.Name.StartsWith('$') && !c.Name.StartsWith('['))
        {
            if (Explicit(c.Name)) Add(c.Name);
            foreach (var path in operands.Where(Explicit)) Add(path);
        }
        Redirections(c, variables);
    }

    private void Read(ShellCommand c, string[] operands)
    {
        var edits = c.Is("sed") && c.Args.Any(arg => arg == "-i" || arg.StartsWith("--in-place"));
        var paths = operands.Where(path => c.Is("cat", "gc", "get-content", "type") || RecordedPaths.LooksLikeFile(path) || Explicit(path)).ToArray();
        var whole = WholeRead(c) || paths.Length == 1 && result.DeliveredBelowLineLimit(c);
        foreach (var path in paths)
            Add(path, edits ? result.Write(FileAction.WritePart) : result.Read(c, path, whole));
    }

    private void Search(ShellCommand c)
    {
        if (c.Args.Contains("--files")) return;
        var positional = ArgumentValues(c).ToArray();
        var namedPattern = c.After("-e", "--regexp", "-Pattern");
        var pattern = namedPattern ?? positional.FirstOrDefault();
        var files = positional.Skip(namedPattern == null ? 1 : 0)
            .Where(path => RecordedPaths.LooksLikeFile(path) || Explicit(path)).ToArray();
        foreach (var file in files)
        {
            var hit = files.Length == 1 && !ListsSearchPaths(c) && !result.DiagnosticOnly &&
                DeliveredSearch(c, file, pattern);
            Add(file, hit ? FileAction.ReadPart : null);
        }
    }

    private bool DeliveredSearch(ShellCommand c, string file, string? pattern)
    {
        if (string.IsNullOrEmpty(pattern) || !ShellSyntax.Visible(result.Output) || result.Sink(c)) return false;
        var lines = result.Output.Split('\n').Select(line => line.TrimEnd('\r'))
            .Where(line => SearchOutput.MatchPath(line) == null && !SearchDiagnostic.IsMatch(line)).ToArray();
        var ownOutput = result.OwnsOutput(c);
        if (ownOutput && result.IsOnlySearch && lines.Any(line => NumberedMatch.IsMatch(line))) return true;
        var matcher = SearchMatcher(c, pattern);
        if (matcher == null) return false;
        var allowBare = ownOutput || ReadsSameFile(c, file);
        return lines.Any(line => SearchHit(line, matcher, allowBare));
    }

    private static Regex? SearchMatcher(ShellCommand c, string pattern)
    {
        var expression = SearchExpression(c, pattern);
        if (expression.Length > 512) return null;
        var ignoreCase = c.Args.Contains("--ignore-case") || SearchFlag(c, 'i') ||
            c.Is("select-string", "sls") && !c.Args.Contains("-CaseSensitive", StringComparer.OrdinalIgnoreCase);
        var options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
        if (ignoreCase) options |= RegexOptions.IgnoreCase;
        try { return new Regex(expression, options); }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    private static string SearchExpression(ShellCommand c, string pattern)
    {
        var literal = SearchFlag(c, 'F') || c.Args.Contains("--fixed-strings") ||
            c.Args.Contains("-SimpleMatch", StringComparer.OrdinalIgnoreCase);
        if (literal) return Regex.Escape(pattern);
        var basic = c.Is("grep") && !SearchFlag(c, 'E') && !SearchFlag(c, 'P') &&
            !c.Args.Contains("--extended-regexp") && !c.Args.Contains("--perl-regexp");
        return basic ? BasicSearchPattern(pattern) : pattern;
    }

    private static bool SearchFlag(ShellCommand c, char flag) => c.Is("rg", "grep") &&
        c.Args.TakeWhile(arg => arg != "--").Any(arg => arg.Length > 1 && arg[0] == '-' &&
            arg.Skip(1).All(char.IsAsciiLetter) && arg.Contains(flag));

    private static string BasicSearchPattern(string pattern) => Regex.Replace(pattern,
        """\[(?:\\.|[^\]\\])*\]|\\.|[(){}+?|]""", match =>
        {
            var value = match.Value;
            if (value.Length == 1) return "\\" + value;
            return value.Length == 2 && value[0] == '\\' && "(){}+?|".Contains(value[1]) ? value[1..] : value;
        });

    private static bool SearchHit(string line, Regex matcher, bool allowBare)
    {
        var numbered = NumberedMatch.Match(line);
        return numbered.Success ? matcher.IsMatch(numbered.Groups[1].Value) :
            allowBare && line.Length > 0 && matcher.IsMatch(line);
    }

    private bool ReadsSameFile(ShellCommand c, string file)
    {
        if (evidence.Paths.Absolute(file, c.Directory) is not { } target) return false;
        return evidence.Shell!.Commands.Where(IsRead).Any(read => ReadTargets(read).Any(path =>
            evidence.Paths.Comparer.Equals(evidence.Paths.Absolute(path, read.Directory), target)));
    }

    private void Write(ShellCommand c, string[] operands)
    {
        if (c.Is("new-item") && c.Args.Contains("Directory", StringComparer.OrdinalIgnoreCase)) return;
        var target = operands.FirstOrDefault();
        if (c.After("-Path", "-LiteralPath", "-FilePath") is { } named)
            target = operands.FirstOrDefault(path => path == named) ?? target;
        if (target == null) return;
        var append = c.Is("add-content") || c.Args.Intersect(["-a", "--append", "-Append"], StringComparer.OrdinalIgnoreCase).Any();
        var pipelineEdit = PreviousReadsTarget(c, target);
        Add(target, result.Write(append || pipelineEdit ? FileAction.WritePart : FileAction.WriteFull));
    }

    private bool PreviousReadsTarget(ShellCommand c, string target)
    {
        var index = evidence.Shell!.Commands.IndexOf(c);
        var targetPath = evidence.Paths.Absolute(target, c.Directory);
        for (var i = index - 1; i >= 0 && evidence.Shell.Commands[i].Separator == "|"; i--)
        {
            var upstream = evidence.Shell.Commands[i];
            var sources = upstream.Is("(get-content") ? upstream.Args.TakeWhile(arg => !arg.StartsWith("-replace")).Select(path => path.TrimEnd(')')) :
                IsRead(upstream) ? ReadTargets(upstream) : [];
            if (targetPath != null && sources
                .Any(path => evidence.Paths.Comparer.Equals(targetPath, evidence.Paths.Absolute(path, upstream.Directory)))) return true;
        }
        return false;
    }

    private void Redirections(ShellCommand c, PowerShellPaths variables)
    {
        if (c.Is("curl", "wget")) Add(c.After("-o", "--output", "--output-document"), result.Write(FileAction.WriteFull));
        foreach (var arg in c.Args.Where(a => a.StartsWith("--filename="))) Add(arg[11..], result.Write(FileAction.WriteFull));
        for (var i = 1; i < c.Args.Length; i++)
        {
            if (!Redirect.IsMatch(c.Args[i - 1]) || variables.Expand(c.Args[i], c.Directory) is not { } target ||
                target.ToLowerInvariant() is "/dev/null" or "$null" or "nul") continue;
            Add(target, result.Write(c.Args[i - 1].EndsWith(">>") ? FileAction.WritePart : FileAction.WriteFull));
        }
    }

    private void Add(string? path, FileAction? action = null) => evidence.Record(path, action, command.Directory);

    private static IEnumerable<string> Operands(ShellCommand c, PowerShellPaths? variables = null)
    {
        var args = ArgumentValues(c);
        foreach (var raw in variables == null ? args : PowerShellPaths.GroupPathExpressions(args))
        {
            var value = variables == null ? raw : variables.Expand(raw, c.Directory);
            if (value is { Length: > 0 } && !value.StartsWith('$') && !int.TryParse(value, out _) &&
                value.IndexOfAny(['(', ')', '*', '|', '?', '=', '<', '>']) < 0) yield return value;
        }
    }

    private static IEnumerable<string> ArgumentValues(ShellCommand c)
    {
        var skip = false;
        var optionsEnded = false;
        foreach (var raw in c.Args)
        {
            if (skip) { skip = false; continue; }
            if (raw == "--" && !optionsEnded) { optionsEnded = true; continue; }
            if (Redirect.IsMatch(raw) || !optionsEnded && TakesValue(c, raw))
            { skip = true; continue; }
            if (optionsEnded || !raw.StartsWith('-')) yield return raw;
        }
    }

    private static bool TakesValue(ShellCommand c, string arg) => OptionsWithValue.Contains(arg) ||
        c.Is("head", "tail") && arg is "-n" or "-c" ||
        c.Is("rg", "grep") && arg is "-A" or "-B" or "-C" or "-g" or "--glob" or "-t" or "--type" or "-T" or "--type-not" or "-m" or "--max-count" ||
        c.Is("select-string", "sls") && arg.Equals("-Context", StringComparison.OrdinalIgnoreCase);

    private static bool Explicit(string value) => value.StartsWith("./") || value.StartsWith(@".\") ||
        value.StartsWith("../") || value.StartsWith(@"..\") || value.StartsWith("~/") ||
        RecordedPaths.IsAbsolute(value.Replace('\\', '/')) || value.StartsWith("file:///");
}
