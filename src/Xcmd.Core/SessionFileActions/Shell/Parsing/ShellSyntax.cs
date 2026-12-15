// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;

namespace Xcmd.Core.SessionFileActions.Shell.Parsing;

internal sealed record ShellCommand(string Name, string[] Args, string Directory, string? Body, string Separator)
{
    public bool Is(params string[] names) => names.Contains(Name, StringComparer.OrdinalIgnoreCase);
    public string? FindOptionValue(params string[] options)
    {
        var index = Array.FindIndex(Args, arg => options.Contains(arg, StringComparer.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < Args.Length ? Args[index + 1] : null;
    }
}

internal static class ShellSyntax
{
    private static readonly Regex Tokens = new("""(?:"(?:\\["\\]|`"|""|[^"])*"|'(?:[^']|'')*'|(?:\d?>>?|&&|\|\||[;|&,\n])|[^\s;|,&'">]+)""");
    private static readonly Regex HereDocument = new("""(?m)<<-?[ \t]*['"]?(\w+)['"]?(?<suffix>[^\r\n]*)\r?\n(?<body>[\s\S]*?)^\1[ \t]*\r?$""");

    public static string RemoveHereDocuments(string script) => HereDocument.Replace(script, "");

    public static List<ShellCommand> Parse(string script, string cwd, RecordedPaths paths)
    {
        var bodies = new Dictionary<string, string>();
        var reader = new CommandReader(cwd, paths, bodies);
        foreach (Match token in Tokens.Matches(MarkBodies(script, bodies)))
            reader.Add(token.Value);
        reader.Finish("");
        return reader.Commands;
    }

    // Replaces each script body that a command reads from standard input with a marker word and adds the body by marker.
    private static string MarkBodies(string script, Dictionary<string, string> bodies)
    {
        string Mark(string body)
        {
            var marker = "__XCMD_BODY_" + bodies.Count;
            bodies.Add(marker, body);
            return marker;
        }
        script = Regex.Replace(script, """(?ms)^@'\s*\n(.*?)\r?\n'@\s*\|\s*(python3?|py)\b""",
            m => m.Groups[2].Value + " - " + Mark(m.Groups[1].Value));
        // A PowerShell here-string is one argument even when its text looks like shell commands.
        script = Regex.Replace(script, """(?ms)@(?<quote>['"])[ \t]*\r?\n.*?^\k<quote>@""", _ => " $__xcmd_here_string ");
        return HereDocument.Replace(script, match => " " + match.Groups["suffix"].Value + " " + Mark(match.Groups["body"].Value));
    }

    // Groups the tokens of a script into commands and follows directory changes between them.
    private sealed class CommandReader(string cwd, RecordedPaths paths, Dictionary<string, string> bodies)
    {
        private readonly List<string> words = [];
        private readonly Stack<string> locations = new();
        // Open braces, true for a statement block and false for a script block argument.
        private readonly Stack<bool> blocks = new();
        private string directory = cwd;
        private string? body;
        public List<ShellCommand> Commands { get; } = [];

        public void Add(string word)
        {
            if (word is ";" or "|" or "&&" or "||" or "\n" or "&")
                Finish(word);
            // The braces of a statement block, as in `if (x) { Get-Content a }`, separate commands.
            // A script block argument, as in `ForEach-Object { $_ }`, stays with its command.
            else if (word == "{" && OpensStatementBlock(words))
            {
                blocks.Push(true);
                Finish(";");
            }
            // A brace without an open brace word closes a block that started inside a word, as in `if(x){`.
            else if (word == "}" && (!blocks.TryPop(out var statementBlock) || statementBlock))
                Finish(";");
            else if (word == "{")
            {
                blocks.Push(false);
                words.Add(word);
            }
            else if (word.Length > 2 && word.EndsWith("){"))
            {
                words.Add(word[..^1]);
                blocks.Push(true);
                Finish(";");
            }
            else if (bodies.TryGetValue(word, out var source))
                body = source;
            else if (word != ",")
                words.Add(word.Trim('"', '\''));
        }

        public void Finish(string separator)
        {
            if (words.Count == 0)
                return;
            SplitAssignment();
            var args = words.Skip(1).ToArray();
            if (!ChangeDirectory(words[0].ToLowerInvariant(), args))
                Commands.Add(new(words[0], args, directory, body, separator));
            words.Clear();
            body = null;
        }

        // `$name=value` becomes the words `$name`, `=` and `value`.
        private void SplitAssignment()
        {
            var assignment = Regex.Match(words[0], @"^(\$\w+)=(.*)$");
            if (!assignment.Success)
                return;
            words[0] = assignment.Groups[1].Value;
            words.Insert(1, "=");
            if (assignment.Groups[2].Length > 0)
                words.Insert(2, assignment.Groups[2].Value);
        }

        // Returns false when the command does not change the directory.
        private bool ChangeDirectory(string name, string[] args)
        {
            if (name is "cd" or "set-location" or "push-location" or "pushd")
            {
                if (name is "pushd" or "push-location")
                    locations.Push(directory);
                directory = paths.Resolve(args.LastOrDefault() ?? "~", directory) ?? "";
                return true;
            }
            if (name is not ("popd" or "pop-location"))
                return false;
            if (locations.TryPop(out var previous))
                directory = previous;
            return true;
        }
    }

    private static bool OpensStatementBlock(List<string> words) => words.Count == 0 || words[^1].EndsWith(')') ||
        words is [var keyword] && keyword.ToLowerInvariant() is "try" or "else" or "finally" or "do";

    // The output is not empty and is not a placeholder for empty output.
    public static bool HasOutput(string output) => output.Trim() is not ("" or "(Bash completed with no output)");
}
