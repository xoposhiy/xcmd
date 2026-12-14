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
        string Body(Match match)
        {
            var marker = "__XCMD_BODY_" + bodies.Count;
            bodies.Add(marker, match.Groups["body"].Value);
            return " " + match.Groups["suffix"].Value + " " + marker;
        }
        script = Regex.Replace(script, """(?ms)^@'\s*\n(.*?)\r?\n'@\s*\|\s*(python3?|py)\b""", m =>
        {
            var key = "__XCMD_BODY_" + bodies.Count;
            bodies.Add(key, m.Groups[1].Value);
            return m.Groups[2].Value + " - " + key;
        });
        // A PowerShell here-string is one argument even when its text looks like shell commands.
        script = Regex.Replace(script, """(?ms)@(?<quote>['"])[ \t]*\r?\n.*?^\k<quote>@""", _ => " $__xcmd_here_string ");
        script = HereDocument.Replace(script, Body);
        var result = new List<ShellCommand>();
        var words = new List<string>();
        var stack = new Stack<string>();
        // Open braces, true for a statement block and false for a script block argument.
        var blocks = new Stack<bool>();
        string? body = null;
        void Finish(string separator)
        {
            if (words.Count == 0)
                return;
            var assignment = Regex.Match(words[0], @"^(\$\w+)=(.*)$");
            if (assignment.Success)
            {
                words[0] = assignment.Groups[1].Value;
                words.Insert(1, "=");
                if (assignment.Groups[2].Length > 0)
                    words.Insert(2, assignment.Groups[2].Value);
            }
            var name = words[0].ToLowerInvariant();
            var args = words.Skip(1).ToArray();
            if (name is "cd" or "set-location" or "push-location" or "pushd")
            {
                if (name is "pushd" or "push-location")
                    stack.Push(cwd);
                cwd = paths.Resolve(args.LastOrDefault() ?? "~", cwd) ?? "";
            }
            else if (name is "popd" or "pop-location")
            {
                if (stack.TryPop(out var previous))
                    cwd = previous;
            }
            else
                result.Add(new(words[0], args, cwd, body, separator));
            words.Clear();
            body = null;
        }
        foreach (Match token in Tokens.Matches(script))
        {
            var word = token.Value;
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
            else if (word == ",")
                continue;
            else if (bodies.TryGetValue(word, out var source))
                body = source;
            else
                words.Add(word.Trim('"', '\''));
        }
        Finish("");
        return result;
    }

    private static bool OpensStatementBlock(List<string> words) => words.Count == 0 || words[^1].EndsWith(')') ||
        words is [var keyword] && keyword.ToLowerInvariant() is "try" or "else" or "finally" or "do";

    // The output is not empty and is not a placeholder for empty output.
    public static bool HasOutput(string output) => output.Trim() is not ("" or "(Bash completed with no output)");
}
