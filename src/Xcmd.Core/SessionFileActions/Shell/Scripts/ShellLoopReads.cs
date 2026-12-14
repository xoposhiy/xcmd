// @implements agent-session-file-actions
using System.IO.Enumeration;
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Scripts;

// Bash loops that print each matching file: with an excerpt (`echo "$name | $(head -n 3 $f)"`) or with numbered contents (`cat -n`).
internal static class ShellLoopReads
{
    private const int MaxFiles = 256;
    private static readonly Regex FirstNumberedLine = new(@"^[ \t]*1\t");
    private const RegexOptions Options = RegexOptions.IgnorePatternWhitespace | RegexOptions.NonBacktracking;
    private static readonly Regex Loop = new("""
        \A\s*
        (?:cd[ \t]+(?<directory>'[^'\r\n]+'|"[^"\r\n]+"|[\w./:-]+)[ \t]*(?:;|&&|\r?\n)\s*)?
        for[ \t]+(?<item>\w+)[ \t]+in[ \t]+(?<folder>[\w./-]*/)?\*(?<extension>\.[\w-]+)
        [ \t]*(?:;|\r?\n)\s*do\s+
        (?<name>\w+)=\$\([ \t]*basename[ \t]+(?<argument>"?\$(?:\w+|\{\w+\})"?)
        [ \t]+(?<suffix>\.[\w-]+)[ \t]*\)[ \t]*(?:;|\r?\n)\s*
        (?:(?<prepare>(?:python3?|py)[ \t]+[\w./$\{\} \t-]+)[ \t]*(?:;|\r?\n)\s*)?
        echo[ \t]+"(?<format>[^\r\n]+)"[ \t]*(?:;|\r?\n)\s*done\s*;?\s*\z
        """, Options);
    private static readonly Regex Format = new("""
        \A(?<key>\$(?:\w+|\{\w+\}))[ \t]+
        (?:\$\((?<count>grep[ \t]+-c[ \t]+[^()\r\n]+)\)(?<unit>[a-zA-Z]{0,8})[ \t]+)?
        \|[ \t]+\$\((?<excerpt>[^()\r\n]+)\)\z
        """, Options);
    private static readonly Regex PathTemplate = new(
        """\A(?<prefix>[\w./-]*)\$(?<name>\w+|\{\w+\})(?<suffix>[\w./-]*)\z""",
        RegexOptions.NonBacktracking);
    private static readonly Regex CharacterFilter = new(
        """\A[ \t]*tr[ \t]+'\\n'[ \t]+' '[ \t]*\z""", RegexOptions.NonBacktracking);

    public static List<RecognizedFile> Recognize(ShellInput input, ShellResult result, RecordedPaths paths)
    {
        if (input.Shell is not (null or ShellKind.Bash) || result.DiagnosticOnly || !ShellSyntax.HasOutput(result.Output))
            return [];
        var loop = Loop.Match(input.Command);
        if (!loop.Success || Value(loop, "extension") != Value(loop, "suffix") || Value(loop, "item") == Value(loop, "name") ||
            Variable(Value(loop, "argument")) != Value(loop, "item"))
            return [];
        var directory = paths.WorkingDirectory;
        if (loop.Groups["directory"].Success)
            directory = paths.Resolve(Value(loop, "directory"), directory) ?? "";
        var format = Format.Match(Value(loop, "format"));
        if (!format.Success || Variable(Value(format, "key")) != Value(loop, "name"))
            return [];
        var target = ExcerptTarget(Value(format, "excerpt"), directory, paths);
        if (target == null || !TryTemplate(target, loop, out var prefix, out var suffix))
            return [];
        if (!MatchesTarget(Value(format, "count"), target, directory, paths) ||
            !MatchesTarget(Value(loop, "prepare"), target, directory, paths))
            return [];

        var unit = Value(format, "unit");
        var counter = format.Groups["count"].Success ? @"\d+" + unit + @"[ \t]+" : "";
        var row = new Regex(@"\A(?<id>[a-zA-Z0-9][\w.-]*)[ \t]+" + counter + @"\|[ \t]+\S",
            RegexOptions.NonBacktracking);
        var lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // An unrelated output line can mean that the displayed rows came from another command.
        var ids = lines.Select(line => Value(row.Match(line), "id")).Distinct().Take(MaxFiles + 1).ToArray();
        if (ids.Length > MaxFiles || ids.Contains(""))
            return [];
        return ids.Select(id => paths.ToRecognizedFile(prefix + id + suffix, FileAction.ReadPart, directory))
            .OfType<RecognizedFile>().ToList();
    }

    private static string? ExcerptTarget(string excerpt, string directory, RecordedPaths paths)
    {
        if (excerpt.IndexOfAny([';', '&', '<', '>', '`']) >= 0)
            return null;
        var parts = excerpt.Split('|');
        var reader = ShellSyntax.Parse(parts[0], directory, paths);
        if (reader is not [var command] || command.Separator.Length > 0 || !parts.Skip(1).All(IsFilter))
            return null;
        return command.Name switch
        {
            "sed" when command.Args is ["-n", var range, var path] &&
                Regex.IsMatch(range, @"\A[1-9]\d*(?:,[1-9]\d*)?p\z") => path,
            "head" or "tail" when command.Args is ["-n" or "-c", var count, var path] &&
                uint.TryParse(count, out var length) && length > 0 => path,
            _ => null,
        };

        bool IsFilter(string part) => CharacterFilter.IsMatch(part) ||
            ShellSyntax.Parse(part, directory, paths) is [var filter] &&
            filter.Separator.Length == 0 && filter.Is("sed", "cut", "head", "tail") && ShellPipes.IsOutputFilter(filter);
    }

    private static bool TryTemplate(string target, Match loop, out string prefix, out string suffix)
    {
        var template = PathTemplate.Match(target);
        var name = Value(template, "name").Trim('{', '}');
        var source = name == Value(loop, "item") && Value(template, "prefix") == "" && Value(template, "suffix") == "";
        prefix = source ? Value(loop, "folder") : Value(template, "prefix");
        suffix = source ? Value(loop, "extension") : Value(template, "suffix");
        return template.Success && (source || name == Value(loop, "name")) && RecordedPaths.LooksLikeFile(prefix + "id" + suffix);
    }

    private static bool MatchesTarget(string command, string target, string directory, RecordedPaths paths) =>
        command.Length == 0 || ShellSyntax.Parse(command, directory, paths) is [var parsed] &&
        parsed.Separator.Length == 0 && parsed.Args.LastOrDefault() == target;

    private static string Variable(string word) => word.Trim('"').TrimStart('$').Trim('{', '}');
    private static string Value(Match match, string name) => match.Groups[name].Value;

    // A Bash loop that prints each file name followed by its numbered contents: `for f in a.txt; do echo "=== $f"; cat -n "$f"; done`.
    public static IEnumerable<RecognizedFile> RecognizeNumbered(List<ShellCommand> commands, ShellResult result, RecordedPaths paths)
    {
        if (result.DiagnosticOnly)
            yield break;
        var lines = result.Output.Replace("\r", "").Split('\n');
        for (var index = 0; index + 3 < commands.Count; index++)
        {
            var loop = commands[index];
            var body = index + 1;
            var start = commands[body];
            if (!start.Is("do"))
                continue;
            if (start.Args.Length == 0 && start.Separator == "\n")
                body++;
            if (body + 2 >= commands.Count)
                continue;
            var header = commands[body];
            var read = commands[body + 1];
            var end = commands[body + 2];
            if (!TryMatch(loop, header, read, end, out var prefix))
                continue;
            for (var line = 0; line + 1 < lines.Length; line++)
            {
                if (!lines[line].StartsWith(prefix, StringComparison.Ordinal) || !FirstNumberedLine.IsMatch(lines[line + 1]))
                    continue;
                var file = lines[line][prefix.Length..];
                if (!loop.Args.Skip(2).Any(pattern => MatchesPattern(pattern, file)))
                    continue;
                if (paths.ToRecognizedFile(file, result.ClassifyRead(read, file, wholeFile: true), read.Directory) is { } found)
                    yield return found;
            }
        }
    }

    private static bool TryMatch(ShellCommand loop, ShellCommand header, ShellCommand read, ShellCommand end, out string prefix)
    {
        prefix = "";
        if (!loop.Is("for") || loop.Separator is not (";" or "\n") || loop.Args is not [var item, "in", _, ..] ||
            !Regex.IsMatch(item, @"^[A-Za-z_]\w*$") || header.Separator is not (";" or "\n") ||
            !read.Is("cat") || read.Separator is not (";" or "\n") ||
            read.Args is not ["-n" or "--number", var operand] || !end.Is("done") || end.Args.Length != 0 ||
            end.Separator is "|" or "&")
            return false;
        if (operand != "$" + item && operand != "$" + "{" + item + "}")
            return false;
        var format = header switch
        {
            { Name: "do", Args: ["echo", var argument] } => argument,
            { Name: "echo", Args: [var argument] } => argument,
            _ => ""
        };
        if (!format.EndsWith(operand, StringComparison.Ordinal))
            return false;
        prefix = format[..^operand.Length];
        return prefix.Length > 0 && prefix.EndsWith(' ') && !prefix.Contains('$') && !prefix.Contains('\\') && !prefix.Contains('\u0060');
    }

    private static bool MatchesPattern(string pattern, string file)
    {
        var slash = pattern.LastIndexOf('/');
        var directory = pattern[..(slash + 1)];
        if (directory.IndexOfAny(['*', '?', '[', '$']) >= 0 ||
            !file.StartsWith(directory, StringComparison.Ordinal) || file.Length <= directory.Length)
            return false;
        var name = file[directory.Length..];
        var leaf = pattern[(slash + 1)..];
        return !name.Contains('/') && !name.Contains('\\') && (!name.StartsWith('.') || leaf.StartsWith('.')) &&
            leaf.IndexOfAny(['[', '$', '\\', '~']) < 0 && FileSystemName.MatchesSimpleExpression(leaf, name, ignoreCase: false);
    }
}
