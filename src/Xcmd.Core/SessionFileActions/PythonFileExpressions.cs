// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

// Recognize the literal subset used by recorded helpers. Unsupported expressions have no value.
internal sealed class PythonFileExpressions(string[] argv, Action<string, FileAction> add, bool visible)
{
    private const string StringToken = """(?:[frbFRB]{0,2})(?:'''[\s\S]*?'''|"{3}[\s\S]*?"{3}|'(?:\\.|[^'\\])*'|"(?:\\.|[^"\\])*")""";
    private static readonly Regex Token = new(StringToken + """|#[^\n]*|\r?\n[ \t]*|[\w]+|[^\s]""");
    private readonly Dictionary<string, string?> bindings = [];
    private sealed record Function(string[] Parameters, List<string[]> Statements);
    private readonly Dictionary<string, Function> functions = [];
    private readonly Dictionary<string, string> handles = [];
    private static readonly HashSet<string> Methods = ["read_text", "read_bytes", "write_text", "write_bytes", "unlink", "touch", "is_file", "stat"];

    internal void Analyze(string source, string output)
    {
        if (source.Length > 131072) return;
        var statement = new List<string>();
        var indent = 0;
        Function? function = null;
        string? loopVar = null;
        string[] names = [];
        void Finish()
        {
            if (statement.Count == 0) return;
            var t = statement.ToArray();
            statement.Clear();
            if (indent == 0) { function = null; loopVar = null; }
            if (indent == 0 && t[0] == "def" && t.Length > 4)
            {
                function = new(Arguments(t, 2).Where(arg => arg.Length > 0).Select(arg => arg[0]).ToArray(), []);
                functions[t[1]] = function;
            }
            else if (t[0] == "for" && indent == 0 && t.Length > 5)
            {
                var glob = Array.IndexOf(t, "glob", 3);
                var pattern = glob < 0 ? null : t.Skip(glob).Select(Literal).FirstOrDefault(v => v != null);
                if (pattern != null && Regex.IsMatch(source, @"(?m)^\s+print\(\s*" + Regex.Escape(t[1]) + @"\s*[,)]"))
                {
                    loopVar = t[1];
                    var match = "^" + Regex.Replace(Regex.Escape(pattern), @"\\\[([a-zA-Z0-9]-[a-zA-Z0-9])]", "[$1]").Replace(@"\*", "[^/]*").Replace(@"\?", "[^/]") + "$";
                    names = output.Split('\n').Select(l => l.Trim().Split(' ')[0]).Where(n => Regex.IsMatch(n, match)).Distinct().ToArray();
                }
            }
            else if (indent > 0 && function != null) function.Statements.Add(t);
            else if (indent > 0 && loopVar != null)
            {
                foreach (var name in names) { bindings[loopVar] = name; Inspect(t); }
                bindings.Remove(loopVar);
            }
            else if (indent == 0 && t[0] is not ("if" or "while" or "try" or "class")) Inspect(t);
        }
        SplitStatements(source, statement, Finish, ref indent);
    }

    private static void SplitStatements(string source, List<string> statement, Action finish, ref int indent)
    {
        var depth = 0;
        foreach (Match token in Token.Matches(source))
        {
            var v = token.Value;
            if (v.StartsWith('#')) continue;
            if (v.StartsWith('\n') || v.StartsWith('\r'))
            {
                if (depth == 0) { finish(); indent = v.TrimStart('\r', '\n').Length; }
            }
            else if (v == ";" && depth == 0) finish();
            else
            {
                statement.Add(v);
                if (v is "(" or "[" or "{") depth++;
                if (v is ")" or "]" or "}") depth = Math.Max(0, depth - 1);
            }
        }
        finish();
    }

    private void Inspect(string[] t, bool allowCall = true)
    {
        var printed = Array.IndexOf(t, "print") is var p && p >= 0 && t.ElementAtOrDefault(p + 1) == "(";
        for (var i = 0; i + 1 < t.Length; i++)
        {
            if (t[i + 1] != "(") continue;
            var args = Arguments(t, i + 1);
            var first = args.FirstOrDefault();
            if (allowCall && functions.TryGetValue(t[i], out var function) && args.Count <= function.Parameters.Length)
            {
                var nested = new PythonFileExpressions(argv, add, visible);
                for (int n = 0; n < args.Count; n++) nested.bindings[function.Parameters[n]] = Value(args[n]);
                foreach (var stmt in function.Statements) nested.Inspect(stmt, false);
            }
            PathMethod(t, i, printed);
            OpenFile(t, i, args, first, printed);
        }
        if (t.Length >= 3 && t[1] == "=") bindings[t[0]] = Value(t[2..]);
    }

    private void PathMethod(string[] t, int i, bool printed)
    {
        if (i >= 2 && t[i - 1] == "." && Methods.Contains(t[i]))
        {
            var start = i - 2;
            if (t[start] == ")")
            {
                int level = 1;
                while (start > 0 && level > 0) { start--; level += t[start] == "(" ? -1 : t[start] == ")" ? 1 : 0; }
                if (start > 0 && t[start - 1] == "Path") start--;
            }
            if (Value(t[start..(i - 1)]) is { } path)
                add(path, t[i] is "write_text" or "write_bytes" or "unlink" or "touch" ? FileAction.Edit :
                    printed && visible && t[i].StartsWith("read") ? FileAction.Read : FileAction.Locate);
        }
        if (t[i] == "read" && printed && visible && i >= 2 && handles.TryGetValue(t[i - 2], out var handle)) add(handle, FileAction.Read);
    }

    private void OpenFile(string[] t, int i, List<string[]> args, string[]? first, bool printed)
    {
        if (first == null || Value(first) is not { } target || t[i] is not ("open" or "imread" or "imwrite")) return;
        var mode = args.Skip(1).Select(a => a.Length > 2 && a[0] == "mode" && a[1] == "=" ? Value(a[2..]) : Value(a)).FirstOrDefault();
        var write = t[i] == "imwrite" || mode?.IndexOfAny(['w', 'a', 'x']) >= 0;
        add(target, write ? FileAction.Edit : printed && visible ? FileAction.Read : FileAction.Locate);
        var alias = Array.IndexOf(t, "as", i);
        if (alias >= 0 && alias + 1 < t.Length) handles[t[alias + 1]] = target;
    }

    internal static IEnumerable<string[]> TopLevelStatements(string source)
    {
        var result = new List<string[]>();
        var tokens = new List<string>();
        var indent = 0;
        void Finish()
        {
            if (indent == 0 && tokens.Count > 0) result.Add(tokens.ToArray());
            tokens.Clear();
        }
        SplitStatements(source, tokens, Finish, ref indent);
        return result;
    }

    internal static string? StringValue(string token)
    {
        if (token.Length < 2 || token[0] is not ('\'' or '"') || token[^1] != token[0]) return null;
        var content = token.Length >= 6 && token.StartsWith(new string(token[0], 3)) ? token[3..^3] : token[1..^1];
        return content.Replace(@"\n", "\n").Replace(@"\'", "'").Replace("\\\"", "\"").Replace(@"\\", @"\");
    }

    private string? Literal(string token)
    {
        var start = token.IndexOfAny(['\'', '"']);
        if (start < 0 || token.Length <= start + 1) return null;
        var data = token[(start + 1)..^1];
        if (data.Contains('\n') || data.Contains('\r')) return null;
        if (token[..start].Contains('f', StringComparison.OrdinalIgnoreCase))
        {
            data = Regex.Replace(data, @"\{([^{}:!]+)\}", m => Value(Token.Matches(m.Groups[1].Value).Select(x => x.Value).ToArray()) ?? "{?}");
            if (data.Contains('{')) return null;
        }
        return data.Replace(@"\\", @"\");
    }

    private string? Value(string[] t)
    {
        if (t.Length == 0 || t.Length > 160) return null;
        if (t.Length == 1) return Literal(t[0]) ?? bindings.GetValueOrDefault(t[0]);
        if (t is ["sys", ".", "argv", "[", var index, "]"] && int.TryParse(index, out var n)) return argv.ElementAtOrDefault(n);
        if (t is [var variable, "[", var start, ":", "]"] && int.TryParse(start, out var offset) && bindings.GetValueOrDefault(variable) is { } word && offset <= word.Length) return word[offset..];
        var cond = Array.IndexOf(t, "if");
        if (cond >= 0 && Regex.Match(string.Concat(t.Skip(cond)), @"^iflen\(sys\.argv\)>(\d+)else") is { Success: true } match)
            return Value(argv.Length > int.Parse(match.Groups[1].Value) ? t[..cond] : t[(Array.IndexOf(t, "else") + 1)..]);
        return Joined(t);
    }

    private string? Joined(string[] t)
    {
        var depth = 0;
        for (int i = t.Length - 1; i >= 0; i--)
        {
            if (t[i] == ")") depth++;
            else if (t[i] == "(") depth--;
            else if (depth == 0 && t[i] is "+" or "/")
                return Value(t[..i]) is { } left && Value(t[(i + 1)..]) is { } right ? left + (t[i] == "/" ? "/" : "") + right : null;
        }
        var paren = Array.IndexOf(t, "(");
        if (paren <= 0 || t[^1] != ")" || string.Concat(t[..paren]) is not ("Path" or "pathlib.Path" or "os.path.join")) return null;
        var parts = Arguments(t, paren).Select(Value).ToArray();
        return parts.Length > 0 && parts.All(v => v != null) ? string.Join('/', parts) : null;
    }

    private static List<string[]> Arguments(string[] t, int paren)
    {
        var args = new List<string[]>();
        var start = paren + 1;
        var depth = 0;
        for (var i = start; i < t.Length; i++)
        {
            if (depth == 0 && t[i] is "," or ")")
            {
                if (i > start) args.Add(t[start..i]);
                start = i + 1;
                if (t[i] == ")") break;
            }
            else if (t[i] is "(" or "[" or "{") depth++;
            else if (t[i] is ")" or "]" or "}") depth--;
        }
        return args;
    }
}
