// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

internal sealed record ShellCommand(string Name, string[] Args, string Directory, string? Body, string Separator)
{
    internal bool Is(params string[] names) => names.Contains(Name, StringComparer.OrdinalIgnoreCase);
    internal string? After(params string[] options)
    {
        var index = Array.FindIndex(Args, arg => options.Contains(arg, StringComparer.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < Args.Length ? Args[index + 1] : null;
    }
}

internal static class ShellSyntax
{
    internal static bool FileLikeOrUri(string path) => FileLike(path) || path.StartsWith("file:///");

    internal static bool FileLike(string path)
    {
        if (path.Length == 0 || path.StartsWith('-') || path.StartsWith('$') || path.Contains("://") || path.Contains("...") ||
            path.IndexOfAny(['<', '>', '{', '}', '|', '=', '*', '?', '\r', '\n', '\t']) >= 0) return false;
        return Regex.IsMatch(path.Replace('\\', '/').Split('/')[^1], @"^(?:\.[\w-]+|[^/\s][^/]*\.[a-z][\w-]{0,15}|makefile|dockerfile|license|readme)$", RegexOptions.IgnoreCase);
    }

    private static readonly Regex Tokens = new("""(?:"(?:\\["\\]|`"|""|[^"])*"|'(?:[^']|'')*'|(?:\d?>>?|&&|\|\||[;|&,\n])|[^\s;|,&'">]+)""");
    private static readonly Regex HereDocument = new("""(?m)<<-?[ \t]*['"]?(\w+)['"]?(?<suffix>[^\r\n]*)\r?\n(?<body>[\s\S]*?)^\1[ \t]*\r?$""");

    internal static string WithoutBodies(string script) => HereDocument.Replace(script, "");

    internal static List<ShellCommand> Parse(string script, string cwd, RecordedPaths paths)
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
        script = HereDocument.Replace(script, Body);
        var result = new List<ShellCommand>();
        var words = new List<string>();
        var stack = new Stack<string>();
        string? body = null;
        void Finish(string separator)
        {
            if (words.Count == 0) return;
            var assignment = Regex.Match(words[0], @"^(\$\w+)=(.*)$");
            if (assignment.Success)
            {
                words[0] = assignment.Groups[1].Value;
                words.Insert(1, "=");
                if (assignment.Groups[2].Length > 0) words.Insert(2, assignment.Groups[2].Value);
            }
            var name = words[0].ToLowerInvariant();
            var args = words.Skip(1).ToArray();
            if (name is "cd" or "set-location" or "push-location" or "pushd")
            {
                if (name is "pushd" or "push-location") stack.Push(cwd);
                cwd = paths.Absolute(args.LastOrDefault() ?? "~", cwd) ?? "";
            }
            else if (name is "popd" or "pop-location")
            {
                if (stack.TryPop(out var previous)) cwd = previous;
            }
            else result.Add(new(words[0], args, cwd, body, separator));
            words.Clear();
            body = null;
        }
        foreach (Match token in Tokens.Matches(script))
        {
            var word = token.Value;
            if (word is ";" or "|" or "&&" or "||" or "\n" or "&") Finish(word);
            else if (word == ",") continue;
            else if (bodies.TryGetValue(word, out var source)) body = source;
            else words.Add(word.Trim('"', '\''));
        }
        Finish("");
        return result;
    }

    internal static bool Visible(string output) => output.Trim() is not ("" or "(Bash completed with no output)");
}
