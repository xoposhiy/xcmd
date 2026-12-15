// @implements agent-session-file-actions
using System.IO.Enumeration;
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Scripts;

// Bash loops that print a file name followed by the output of cat -n.
internal static class ShellNumberedLoopReads
{
    private static readonly Regex FirstNumberedLine = new(@"^[ \t]*1\t");

    public static IEnumerable<RecognizedFile> Recognize(IReadOnlyList<ShellCommand> commands, ShellResult result, RecordedPaths paths)
    {
        if (result.DiagnosticOnly)
            yield break;
        var lines = result.Output.Replace("\r", "").Split('\n');
        for (var index = 0; index + 3 < commands.Count; index++)
        {
            if (MatchLoop(commands, index) is not { } loop)
                continue;
            foreach (var file in ReadFileNames(lines, loop.Prefix, loop.Patterns))
            {
                var action = result.ClassifyRead(loop.Read, file, wholeFile: true);
                if (paths.ToRecognizedFile(file, action, loop.Read.Directory) is { } found)
                    yield return found;
            }
        }
    }

    private static (ShellCommand Read, string Prefix, IEnumerable<string> Patterns)? MatchLoop(IReadOnlyList<ShellCommand> commands, int index)
    {
        var loop = commands[index];
        if (!loop.Is("for") || loop.Separator is not (";" or "\n") || loop.Args is not [var item, "in", _, ..] ||
            !Regex.IsMatch(item, @"^[A-Za-z_]\w*$"))
            return null;

        var body = index + 1;
        var start = commands[body];
        if (!start.Is("do"))
            return null;
        if (start.Args.Length == 0 && start.Separator == "\n")
            body++;
        if (body + 2 >= commands.Count)
            return null;

        var read = commands[body + 1];
        var end = commands[body + 2];
        if (!read.Is("cat") || read.Separator is not (";" or "\n") ||
            read.Args is not ["-n" or "--number", var operand] || !end.Is("done") || end.Args.Length != 0 ||
            end.Separator is "|" or "&")
            return null;
        if (operand != "$" + item && operand != "${" + item + "}")
            return null;

        var prefix = HeaderPrefix(commands[body], operand);
        return prefix == null ? null : (read, prefix, loop.Args.Skip(2));
    }

    private static string? HeaderPrefix(ShellCommand header, string operand)
    {
        if (header.Separator is not (";" or "\n"))
            return null;
        var format = header switch
        {
            { Name: "do", Args: ["echo", var argument] } => argument,
            { Name: "echo", Args: [var argument] } => argument,
            _ => ""
        };
        if (!format.EndsWith(operand, StringComparison.Ordinal))
            return null;
        var prefix = format[..^operand.Length];
        return prefix.EndsWith(' ') && prefix.IndexOfAny(['$', '\\', '\u0060']) < 0 ? prefix : null;
    }

    private static IEnumerable<string> ReadFileNames(string[] lines, string prefix, IEnumerable<string> patterns)
    {
        for (var line = 0; line + 1 < lines.Length; line++)
        {
            if (!lines[line].StartsWith(prefix, StringComparison.Ordinal) || !FirstNumberedLine.IsMatch(lines[line + 1]))
                continue;
            var file = lines[line][prefix.Length..];
            if (patterns.Any(pattern => MatchesPattern(pattern, file)))
                yield return file;
        }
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
