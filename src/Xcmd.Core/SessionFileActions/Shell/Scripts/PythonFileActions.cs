// @implements agent-session-file-actions
using System.Globalization;
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Scripts;

// Files that a Python script reads or writes. The recognizer evaluates only the literal subset that recorded
// helper scripts use. An unsupported expression has no value.
internal sealed class PythonFileActions(string[] argv, ShellResult result, ShellCommand operation, RecordedPaths paths)
{
    // Limits keep recognition fast on large or generated scripts.
    private const int MaxSourceLength = 131072;
    private const int MaxExpressionTokens = 160;
    private const int MaxLoopValues = 256;
    private const int MaxLoopStatements = 8192;
    private const string StringToken = """(?:[frbFRB]{0,2})(?:'''[\s\S]*?'''|"{3}[\s\S]*?"{3}|'(?:\\.|[^'\\])*'|"(?:\\.|[^"\\])*")""";
    private static readonly Regex Token = new(StringToken + """|#[^\n]*|\r?\n[ \t]*|[\w]+|[^\s]""");
    private readonly Dictionary<string, Binding> bindings = [];
    private readonly List<RecognizedFile> files = [];
    private sealed record FileContent(string Path, bool Modified);
    // What the recognizer knows about one variable: a text value, file content or rows of a list of tuples.
    private sealed record Binding(string? Value = null, FileContent? Content = null, string?[][]? Rows = null);
    private sealed record Function(string[] Parameters, List<Statement> Body);
    private sealed record Statement(int Indent, string[] Code);
    private readonly Dictionary<string, Function> functions = [];
    private readonly Dictionary<string, string> handles = [];
    private static readonly HashSet<string> Methods = ["read_text", "read_bytes", "readline", "write_text", "write_bytes", "unlink", "touch", "is_file", "stat"];

    // Relative paths in the script start from the directory of the command that runs the script.
    public static List<RecognizedFile> Recognize(string source, string[] argv, ShellCommand operation, ShellResult result, RecordedPaths paths)
    {
        var script = new PythonFileActions(argv, result, operation, paths);
        if (source.Length <= MaxSourceLength)
            script.InspectBlock(ReadStatements(source), allowCalls: true);
        return script.files;
    }

    private void Record(string path, FileAction? action)
    {
        if (paths.ToRecognizedFile(path, action, operation.Directory) is { } file)
            files.Add(file);
    }

    private string? Absolute(string path) => paths.Resolve(path, operation.Directory);

    private void InspectBlock(List<Statement> statements, bool allowCalls)
    {
        if (statements.Count == 0)
            return;
        var indent = statements[0].Indent;
        for (var index = 0; index < statements.Count; index++)
        {
            var statement = statements[index];
            if (statement.Indent != indent)
                continue;
            var code = statement.Code;
            if (code[0] is "return" or "raise")
                break;
            if (code[0] is "def" or "for" && code.Length > 4)
            {
                index = InspectCompoundStatement(statements, index, allowCalls) - 1;
                continue;
            }
            if (code[0] is not ("if" or "while" or "try" or "class" or "global"))
                Inspect(code, allowCalls);
        }
    }

    private int InspectCompoundStatement(List<Statement> statements, int index, bool allowCalls)
    {
        var (indent, code) = statements[index];
        var end = index + 1;
        while (end < statements.Count && statements[end].Indent > indent)
            end++;
        var body = statements.GetRange(index + 1, end - index - 1);
        if (code[0] == "for")
            InspectLoop(code, body, allowCalls);
        else if (allowCalls)
        {
            var colon = TopLevelOperator(code, ":");
            if (colon >= 0 && colon < code.Length - 1)
                body.Insert(0, new(indent + 1, code[(colon + 1)..]));
            functions[code[1]] = new(Arguments(code, 2).Select(arg => arg[0]).ToArray(), body);
        }
        return end;
    }

    private static List<Statement> ReadStatements(string source)
    {
        var statements = new List<Statement>();
        var statement = new List<string>();
        var indent = 0;
        void Finish()
        {
            if (statement.Count == 0)
                return;
            statements.Add(new(indent, statement.ToArray()));
            statement.Clear();
        }
        SplitStatements(source, statement, Finish, ref indent);
        return statements;
    }

    private void InspectLoop(string[] code, List<Statement> body, bool allowCalls)
    {
        if (body.Count == 0 || code[^1] != ":" ||
            body.Any(item => item.Code.Any(token => token is "break" or "continue" or "raise")))
            return;
        var inIndex = Array.IndexOf(code, "in");
        if (inIndex < 2)
            return;
        var names = code[1..inIndex].Where(token => token != ",").ToArray();
        if (names.Any(name => !Regex.IsMatch(name, @"^[A-Za-z_]\w*$")))
            return;
        var iterable = code[(inIndex + 1)..^1];
        var direct = DirectStatements(body);
        var values = iterable is ["range", "(", .., ")"] ? RangeValues(iterable).Select(value => new string?[] { value }).ToArray() :
            ListValues(iterable);
        if (values == null)
        {
            MarkEditedContent(names, direct);
            return;
        }
        if (values.Any(row => row.Length != names.Length))
            return;
        if (values.Length * direct.Length > MaxLoopStatements)
            return;
        InspectLoopValues(names, values, direct, allowCalls);
    }

    private void InspectLoopValues(string[] names, string?[][] values, string[][] statements, bool allowCalls)
    {
        foreach (var row in values)
        {
            for (var index = 0; index < names.Length; index++)
                bindings[names[index]] = new(row[index]);
            foreach (var stmt in statements)
                if (stmt[0] is not ("def" or "if" or "while" or "for" or "try" or "class" or "return"))
                    Inspect(stmt, allowCalls);
        }
    }

    // A loop over unknown values, such as `for a, b in pairs.items(): s = s.replace(a, b)`, still changes the content in s.
    private void MarkEditedContent(string[] loopNames, string[][] statements)
    {
        foreach (var name in loopNames)
            bindings[name] = new();
        foreach (var statement in statements)
        {
            if (statement is not [var name, "=", _, ..] || loopNames.Contains(name) ||
                Known(name).Content is not { } content ||
                Content(statement[2..]) is not { Modified: true } edited || edited.Path != content.Path)
                continue;
            bindings[name] = Known(name) with
            {
                Content = edited
            };
        }
    }

    private static string[][] DirectStatements(List<Statement> body) => body.Count == 0 ? [] :
        body.Where(item => item.Indent == body[0].Indent).Select(item => item.Code).ToArray();

    private static string[] RangeValues(string[] code)
    {
        var args = Arguments(code, 1);
        if (args.Count is < 1 or > 2 || args.Any(arg => arg.Length != 1 || !int.TryParse(arg[0], out _)))
            return [];
        var end = int.Parse(args[^1][0], CultureInfo.InvariantCulture);
        var start = args.Count == 1 ? 0 : int.Parse(args[0][0], CultureInfo.InvariantCulture);
        var count = (long)end - start;
        return count is > 0 and <= MaxLoopValues
            ? Enumerable.Range(start, (int)count).Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray()
            : [];
    }

    private string?[][]? ListValues(string[] expression)
    {
        if (expression is [var name])
            return Known(name).Rows;
        if (expression is not (["[", .., "]"] or ["(", .., ")"]))
            return null;
        var rows = Arguments(expression, 0, expression[^1]);
        if (expression[0] == "(" && rows is [var row] && expression[^2] != ",")
            return ListValues(row);
        if (rows.Count > MaxLoopValues)
            return null;
        var values = rows.Select(row => row is ["(", .., ")"]
            ? Arguments(row, 0).Select(Value).ToArray()
            : new[] { Value(row) }).ToArray();
        return values.All(row => row.Length > 0 && row.All(value => value != null)) ? values : null;
    }

    private static void SplitStatements(string source, List<string> statement, Action finish, ref int indent)
    {
        var depth = 0;
        foreach (Match token in Token.Matches(source))
        {
            var v = token.Value;
            if (v.StartsWith('#'))
                continue;
            if (v.StartsWith('\n') || v.StartsWith('\r'))
            {
                if (depth != 0)
                    continue;
                finish();
                indent = v.TrimStart('\r', '\n').Length;
                continue;
            }
            if (v == ";" && depth == 0)
            {
                finish();
                continue;
            }
            statement.Add(v);
            if (v is "(" or "[" or "{")
                depth++;
            if (v is ")" or "]" or "}")
                depth = Math.Max(0, depth - 1);
        }
        finish();
    }

    private void Inspect(string[] t, bool allowCall = true)
    {
        var printed = Array.IndexOf(t, "print") is var p && p >= 0 && t.ElementAtOrDefault(p + 1) == "(";
        if (t is ["print", "(", var binding, ")"] && Known(binding).Content is { } content)
            Record(content.Path, result.ClassifyRead(operation, content.Path, wholeFile: !content.Modified));
        for (var i = 0; i + 1 < t.Length; i++)
        {
            if (t[i + 1] != "(")
                continue;
            var args = Arguments(t, i + 1);
            var first = args.FirstOrDefault();
            if (allowCall && i == 0 && functions.TryGetValue(t[i], out var function) && args.Count == function.Parameters.Length)
                InspectFunction(function, args);
            InspectPathMethod(t, i, printed);
            InspectHandleRead(t, i, printed);
            OpenFile(t, i, args, first, printed);
        }
        if (t.Length >= 3 && t[1] == "=")
            Assign(t[0], t[2..]);
    }

    // In `x = f(x)`, the content and rows of f(x) see the new text value of x and the old content and rows.
    private void Assign(string name, string[] expression)
    {
        bindings[name] = Known(name) with
        {
            Value = Value(expression)
        };
        bindings[name] = Known(name) with
        {
            Content = Content(expression),
            Rows = ListValues(expression)
        };
    }

    private Binding Known(string name) => bindings.GetValueOrDefault(name) ?? new();

    private void InspectFunction(Function function, List<string[]> args)
    {
        var nested = new PythonFileActions(argv, result, operation, paths);
        var globals = DirectStatements(function.Body).Where(stmt => stmt[0] == "global")
            .SelectMany(stmt => stmt.Skip(1).Where(token => token != ",")).Distinct().ToArray();
        foreach (var name in globals)
            CopyBinding(name, nested);
        for (var index = 0; index < args.Count; index++)
        {
            var name = function.Parameters[index];
            nested.bindings[name] = new(Value(args[index]), Content(args[index]), ListValues(args[index]));
        }
        nested.InspectBlock(function.Body, allowCalls: false);
        files.AddRange(nested.files);
        foreach (var name in globals)
            nested.CopyBinding(name, this);
    }

    private void CopyBinding(string name, PythonFileActions target) => target.bindings[name] = Known(name);

    private void InspectPathMethod(string[] tokens, int method, bool printed)
    {
        if (method < 2 || tokens[method - 1] != "." || !Methods.Contains(tokens[method]))
            return;
        var start = PathReceiverStart(tokens, method - 2);
        if (Value(tokens[start..(method - 1)]) is not { } path)
            return;
        Record(path, tokens[method] switch
        {
            "write_text" or "write_bytes" => result.ClassifyWrite(ChangesExistingContent(path, Arguments(tokens, method + 1).FirstOrDefault())
                ? FileAction.WritePart : FileAction.WriteFull),
            "read_text" or "read_bytes" when printed => result.ClassifyRead(operation, path, !IsTransformed(tokens)),
            _ => null
        });
    }

    private static int PathReceiverStart(string[] tokens, int start)
    {
        if (tokens[start] != ")")
            return start;
        var level = 1;
        while (start > 0 && level > 0)
        {
            start--;
            level += tokens[start] == "(" ? -1 : tokens[start] == ")" ? 1 : 0;
        }
        return start > 0 && tokens[start - 1] == "Path" ? start - 1 : start;
    }

    private void InspectHandleRead(string[] tokens, int method, bool printed)
    {
        if (tokens[method] is not ("read" or "readline" or "readlines") || !printed || method < 2 ||
            !handles.TryGetValue(tokens[method - 2], out var path))
            return;
        var wholeFile = tokens[method] != "readline" && tokens.ElementAtOrDefault(method + 2) == ")" && !IsTransformed(tokens);
        Record(path, result.ClassifyRead(operation, path, wholeFile));
    }

    private void OpenFile(string[] t, int i, List<string[]> args, string[]? first, bool printed)
    {
        if (first == null || Value(first) is not { } target || t[i] is not ("open" or "imread" or "imwrite"))
            return;
        if (t[i] == "open")
            InspectOpen(t, i, args, target, printed);
        else
            Record(target, t[i] == "imwrite" ? result.ClassifyWrite(FileAction.WriteFull) :
            printed ? result.ClassifyRead(operation, target, wholeFile: false) : null);
    }

    private void InspectOpen(string[] t, int i, List<string[]> args, string target, bool printed)
    {
        var mode = args.Skip(1).Select(a => a.Length > 2 && a[0] == "mode" && a[1] == "=" ? Value(a[2..]) : Value(a)).FirstOrDefault();
        var method = MethodAfterCall(t, i + 1);
        if (mode?.IndexOfAny(['w', 'a', 'x', '+']) >= 0)
        {
            var part = mode.Contains('a') || mode.StartsWith("r+") ||
                method >= 0 && t[method] == "write" && ChangesExistingContent(target, Arguments(t, method + 1).FirstOrDefault());
            Record(target, result.ClassifyWrite(part ? FileAction.WritePart : FileAction.WriteFull));
        }
        else
        {
            var reads = method >= 0 && t[method] is "read" or "readline" or "readlines";
            var whole = reads && t[method] != "readline" && t.ElementAtOrDefault(method + 2) == ")" && !IsTransformed(t);
            Record(target, printed && reads ? result.ClassifyRead(operation, target, whole) : null);
        }
        var alias = Array.IndexOf(t, "as", i);
        if (alias >= 0 && alias + 1 < t.Length)
            handles[t[alias + 1]] = target;
    }

    private static int MethodAfterCall(string[] tokens, int paren)
    {
        var depth = 1;
        for (var index = paren + 1; index < tokens.Length; index++)
        {
            if (tokens[index] == "(")
                depth++;
            if (tokens[index] != ")" || --depth != 0)
                continue;
            return tokens.ElementAtOrDefault(index + 1) == "." && tokens.ElementAtOrDefault(index + 3) == "("
                ? index + 2 : -1;
        }
        return -1;
    }

    private static bool IsTransformed(string[] tokens) => tokens.Contains(":") || tokens.Contains("replace");

    private bool ChangesExistingContent(string target, string[]? expression) =>
        expression != null && Content(expression) is { Modified: true } content &&
        Absolute(target) is { } path && Absolute(content.Path) is { } origin &&
        RecordedPaths.ComparisonKey(path) == RecordedPaths.ComparisonKey(origin);

    private FileContent? Content(string[] expression)
    {
        if (expression is [var name])
            return Known(name).Content;
        if (expression.Length is 0 or > MaxExpressionTokens)
            return null;
        var plus = TopLevelOperator(expression, "+");
        if (plus >= 0)
            return CombinedContent(expression, plus);
        if (expression is [var sliced, "[", .. var range, "]"] &&
            TopLevelOperator(range, ":") >= 0 &&
            Known(sliced).Content is { } original)
            return original with
            {
                Modified = true
            };
        if (expression is ["re", ".", "sub", "(", .., ")"] &&
            Arguments(expression, 3).ElementAtOrDefault(2) is { } input && Content(input) is { } subject)
            return subject with
            {
                Modified = true
            };
        var method = MethodAtEnd(expression);
        if (method >= 2 && expression[method] is "strip" or "rstrip" or "lstrip" or "replace" &&
            Content(expression[..(method - 1)]) is { } sourceContent)
            return sourceContent with
            {
                Modified = true
            };
        return ReadContent(expression, method);
    }

    private FileContent? CombinedContent(string[] expression, int plus)
    {
        var left = Content(expression[..plus]);
        var right = Content(expression[(plus + 1)..]);
        if (left != null && right != null && left.Path != right.Path)
            return null;
        return (left ?? right) is { } source ? source with
        {
            Modified = true
        } : null;
    }

    private static int MethodAtEnd(string[] expression)
    {
        if (expression[^1] != ")")
            return -1;
        var depth = 1;
        for (var index = expression.Length - 2; index >= 2; index--)
        {
            if (expression[index] == ")")
                depth++;
            if (expression[index] != "(" || --depth != 0)
                continue;
            return expression[index - 2] == "." ? index - 1 : -1;
        }
        return -1;
    }

    private FileContent? ReadContent(string[] expression, int method)
    {
        if (method < 2 || expression[method] is not ("read_text" or "read_bytes" or "read"))
            return null;
        var receiver = expression[..(method - 1)];
        if (expression[method] == "read" && receiver is [.., ")"])
        {
            var open = Array.IndexOf(receiver, "(");
            if (open > 0 && receiver[..open] is ["open"] or ["io", ".", "open"])
                receiver = Arguments(receiver, open).FirstOrDefault() ?? [];
        }
        return Value(receiver) is { } path ? new(path, false) : null;
    }

    private static int TopLevelOperator(string[] expression, string operation)
    {
        var depth = 0;
        for (var index = expression.Length - 1; index >= 0; index--)
        {
            var token = expression[index];
            if (token is ")" or "]" or "}")
                depth++;
            else if (token is "(" or "[" or "{")
                depth--;
            else if (depth == 0 && token == operation)
                return index;
        }
        return -1;
    }

    private string? Literal(string token)
    {
        var start = token.IndexOfAny(['\'', '"']);
        if (start < 0)
            return null;
        var quote = token[start];
        var width = token.AsSpan(start).StartsWith(quote == '\'' ? "'''" : "\"\"\"") ? 3 : 1;
        if (token.Length < start + 2 * width)
            return null;
        var data = token[(start + width)..^width];
        if (token[..start].Contains('f', StringComparison.OrdinalIgnoreCase))
        {
            data = Regex.Replace(data, @"\{([^{}:!]+)(?::0([1-8])d)?\}", m =>
            {
                var value = Value(Token.Matches(m.Groups[1].Value).Select(x => x.Value).ToArray());
                if (!m.Groups[2].Success)
                    return value ?? "{?}";
                return int.TryParse(value, CultureInfo.InvariantCulture, out var number)
                    ? number.ToString("D" + m.Groups[2].Value, CultureInfo.InvariantCulture) : "{?}";
            });
            if (data.Contains('{'))
                return null;
        }
        return data.Replace(@"\\", @"\");
    }

    private string? Value(string[] t)
    {
        if (t.Length == 0 || t.Length > MaxExpressionTokens)
            return null;
        if (t.Length == 1)
            return Literal(t[0]) ?? Known(t[0]).Value;
        if (t is ["sys", ".", "argv", "[", var index, "]"] && int.TryParse(index, out var n))
            return argv.ElementAtOrDefault(n);
        if (t is [var variable, "[", var start, ":", "]"] && int.TryParse(start, out var offset) && Known(variable).Value is { } word && offset <= word.Length)
            return word[offset..];
        var cond = Array.IndexOf(t, "if");
        if (cond >= 0 && Regex.Match(string.Concat(t.Skip(cond)), @"^iflen\(sys\.argv\)>(\d+)else") is { Success: true } match)
            return Value(argv.Length > int.Parse(match.Groups[1].Value) ? t[..cond] : t[(Array.IndexOf(t, "else") + 1)..]);
        return Joined(t);
    }

    private string? Joined(string[] t)
    {
        var op = JoinOperator(t);
        if (op >= 0)
            return Value(t[..op]) is { } left && Value(t[(op + 1)..]) is { } right ? left + (t[op] == "/" ? "/" : "") + right : null;
        var paren = Array.IndexOf(t, "(");
        if (paren <= 0 || t[^1] != ")" || string.Concat(t[..paren]) is not ("Path" or "pathlib.Path" or "os.path.join"))
            return null;
        var parts = Arguments(t, paren).Select(Value).ToArray();
        return parts.Length > 0 && parts.All(v => v != null) ? string.Join('/', parts) : null;
    }

    private static int JoinOperator(string[] t)
    {
        var depth = 0;
        for (int i = t.Length - 1; i >= 0; i--)
        {
            if (t[i] == ")")
                depth++;
            else if (t[i] == "(")
                depth--;
            else if (depth == 0 && t[i] is "+" or "/")
                return i;
        }
        return -1;
    }

    private static List<string[]> Arguments(string[] t, int paren, string closing = ")")
    {
        var args = new List<string[]>();
        var start = paren + 1;
        var depth = 0;
        for (var i = start; i < t.Length; i++)
        {
            if (depth == 0 && (t[i] == "," || t[i] == closing))
            {
                if (i > start)
                    args.Add(t[start..i]);
                start = i + 1;
                if (t[i] == closing)
                    break;
            }
            else if (t[i] is "(" or "[" or "{")
                depth++;
            else if (t[i] is ")" or "]" or "}")
                depth--;
        }
        return args;
    }
}
