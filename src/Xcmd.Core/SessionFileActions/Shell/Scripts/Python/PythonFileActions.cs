// @implements agent-session-file-actions
using System.Globalization;
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;
using static Xcmd.Core.SessionFileActions.Shell.Scripts.Python.PythonTokens;

namespace Xcmd.Core.SessionFileActions.Shell.Scripts.Python;

// Files that a Python script reads or writes. The recognizer follows top-level statements, loops over
// known values and calls of functions that the script defines.
internal sealed class PythonFileActions
{
    // Limits keep recognition fast on large or generated scripts.
    private const int MaxSourceLength = 131072;
    private const int MaxLoopStatements = 8192;
    private sealed record Function(string[] Parameters, List<PythonStatement> Body);

    private readonly PythonScope scope;
    private readonly PythonFileCalls calls;
    private readonly Dictionary<string, Function> functions = [];

    private PythonFileActions(PythonScope scope, PythonFileCalls calls)
    {
        this.scope = scope;
        this.calls = calls;
    }

    private List<RecognizedFile> Files => calls.Files;

    // The script path and its arguments, after the interpreter options that recorded commands use.
    public static string[] ScriptArguments(ShellCommand python) =>
        python.Args.SkipWhile(arg => arg is "-u" or "-B" or "-I" or "--").ToArray();

    // Relative paths in the script start from the directory of the command that runs the script.
    public static List<RecognizedFile> Recognize(string source, ShellCommand operation, ShellResult result, RecordedPaths paths)
    {
        var scope = new PythonScope(ScriptArguments(operation));
        var script = new PythonFileActions(scope, new PythonFileCalls(scope, result, operation, paths));
        if (source.Length <= MaxSourceLength)
            script.InspectBlock(PythonStatements.Read(source), allowCalls: true);
        return script.Files;
    }

    private void InspectBlock(List<PythonStatement> statements, bool allowCalls)
    {
        if (statements.Count == 0)
            return;
        var indent = statements[0].Indent;
        for (var index = 0; index < statements.Count; index++)
        {
            var (statementIndent, code) = statements[index];
            if (statementIndent != indent)
                continue;
            if (code[0] is "return" or "raise")
                break;
            if (StartsBody(code))
                index = InspectCompoundStatement(statements, index, allowCalls) - 1;
            else if (code[0] is not ("if" or "while" or "try" or "class" or "global"))
                Inspect(code, allowCalls);
        }
    }

    // A function definition or a loop whose body the recognizer follows.
    private static bool StartsBody(string[] code) => code[0] is "def" or "for" && code.Length > 4;

    private int InspectCompoundStatement(List<PythonStatement> statements, int index, bool allowCalls)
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

    private void InspectLoop(string[] code, List<PythonStatement> body, bool allowCalls)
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
        var direct = PythonStatements.Direct(body);
        var values = scope.LoopRows(code[(inIndex + 1)..^1]);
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
                scope.SetValue(names[index], row[index]);
            foreach (var stmt in statements)
                if (stmt[0] is not ("def" or "if" or "while" or "for" or "try" or "class" or "return"))
                    Inspect(stmt, allowCalls);
        }
    }

    // A loop over unknown values, such as `for a, b in pairs.items(): s = s.replace(a, b)`, still changes the content in s.
    private void MarkEditedContent(string[] loopNames, string[][] statements)
    {
        foreach (var name in loopNames)
            scope.Forget(name);
        foreach (var statement in statements)
        {
            if (statement is not [var name, "=", _, ..] || loopNames.Contains(name) ||
                scope.ContentOf(name) is not { } content ||
                scope.Content(statement[2..]) is not { Modified: true } edited || edited.Path != content.Path)
                continue;
            scope.SetContent(name, edited);
        }
    }

    private void Inspect(string[] t, bool allowCall = true)
    {
        var printed = PythonFileCalls.Prints(t);
        calls.InspectPrint(t);
        for (var i = 0; i + 1 < t.Length; i++)
        {
            if (t[i + 1] != "(")
                continue;
            var call = new PythonCall(t, i, Arguments(t, i + 1));
            if (allowCall && i == 0 && functions.TryGetValue(t[i], out var function) && call.Arguments.Count == function.Parameters.Length)
                InspectFunction(function, call.Arguments);
            calls.Inspect(call, printed);
        }
        if (t.Length >= 3 && t[1] == "=")
            scope.Assign(t[0], t[2..]);
    }

    private void InspectFunction(Function function, List<string[]> args)
    {
        var nestedScope = scope.Nested();
        var nested = new PythonFileActions(nestedScope, calls.In(nestedScope));
        var globals = PythonStatements.Direct(function.Body).Where(stmt => stmt[0] == "global")
            .SelectMany(stmt => stmt.Skip(1).Where(token => token != ",")).Distinct().ToArray();
        foreach (var name in globals)
            scope.CopyTo(name, nested.scope);
        for (var index = 0; index < args.Count; index++)
            nested.scope.BindArgument(function.Parameters[index], args[index], scope);
        nested.InspectBlock(function.Body, allowCalls: false);
        Files.AddRange(nested.Files);
        foreach (var name in globals)
            nested.scope.CopyTo(name, scope);
    }
}

// The files that calls in Python statements read or write: `open`, file handles, `Path` methods and image files.
// A read counts only when the statement prints what it reads.
internal sealed class PythonFileCalls(PythonScope scope, ShellResult result, ShellCommand operation, RecordedPaths paths)
{
    private static readonly HashSet<string> Methods = ["read_text", "read_bytes", "readline", "write_text", "write_bytes", "unlink", "touch", "is_file", "stat"];
    // File handles from `with open(...) as name`, by name.
    private readonly Dictionary<string, string> handles = [];

    public List<RecognizedFile> Files { get; } = [];

    // The calls of a function body, which sees its own scope and has its own file handles.
    public PythonFileCalls In(PythonScope functionScope) => new(functionScope, result, operation, paths);

    public static bool Prints(string[] statement) =>
        Array.IndexOf(statement, "print") is var p && p >= 0 && statement.ElementAtOrDefault(p + 1) == "(";

    // `print(text)` delivers file content that an earlier statement read into `text`.
    public void InspectPrint(string[] statement)
    {
        if (statement is ["print", "(", var binding, ")"] && scope.ContentOf(binding) is { } content)
            Record(content.Path, result.ClassifyRead(operation, content.Path, wholeFile: !content.Modified));
    }

    public void Inspect(PythonCall call, bool printed)
    {
        InspectPathMethod(call, printed);
        InspectHandleRead(call, printed);
        InspectOpen(call, printed);
    }

    private void Record(string path, FileAction? action)
    {
        if (paths.ToRecognizedFile(path, action, operation.Directory) is { } file)
            Files.Add(file);
    }

    private void InspectPathMethod(PythonCall call, bool printed)
    {
        var (tokens, method, _) = call;
        if (method < 2 || tokens[method - 1] != "." || !Methods.Contains(call.Method))
            return;
        var start = ReceiverStart(tokens, method - 2);
        if (scope.Value(tokens[start..(method - 1)]) is not { } path)
            return;
        Record(path, call.Method switch
        {
            "write_text" or "write_bytes" => result.ClassifyWrite(ChangesExistingContent(path, call.Arguments.FirstOrDefault())
                ? FileAction.WritePart : FileAction.WriteFull),
            "read_text" or "read_bytes" when printed => result.ClassifyRead(operation, path, !IsTransformed(tokens)),
            _ => null
        });
    }

    private void InspectHandleRead(PythonCall call, bool printed)
    {
        var (tokens, method, _) = call;
        if (call.Method is not ("read" or "readline" or "readlines") || !printed || method < 2 ||
            !handles.TryGetValue(tokens[method - 2], out var path))
            return;
        Record(path, result.ClassifyRead(operation, path, ReadsWholeFile(tokens, method)));
    }

    private void InspectOpen(PythonCall call, bool printed)
    {
        if (call.Arguments.FirstOrDefault() is not { } first || scope.Value(first) is not { } target ||
            call.Method is not ("open" or "imread" or "imwrite"))
            return;
        if (call.Method == "open")
            InspectOpenFile(call, target, printed);
        else
            Record(target, call.Method == "imwrite" ? result.ClassifyWrite(FileAction.WriteFull) :
            printed ? result.ClassifyRead(operation, target, wholeFile: false) : null);
    }

    private void InspectOpenFile(PythonCall call, string target, bool printed)
    {
        var (t, i, args) = call;
        var mode = args.Skip(1).Select(a => a.Length > 2 && a[0] == "mode" && a[1] == "=" ? scope.Value(a[2..]) : scope.Value(a)).FirstOrDefault();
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
            Record(target, printed && reads ? result.ClassifyRead(operation, target, ReadsWholeFile(t, method)) : null);
        }
        var alias = Array.IndexOf(t, "as", i);
        if (alias >= 0 && alias + 1 < t.Length)
            handles[t[alias + 1]] = target;
    }

    // `read()` and `readlines()` without arguments read the whole file, unless the statement slices or replaces the text.
    private static bool ReadsWholeFile(string[] tokens, int method) =>
        tokens[method] != "readline" && tokens.ElementAtOrDefault(method + 2) == ")" && !IsTransformed(tokens);

    private static bool IsTransformed(string[] tokens) => tokens.Contains(":") || tokens.Contains("replace");

    private bool ChangesExistingContent(string target, string[]? expression) =>
        expression != null && scope.Content(expression) is { Modified: true } content &&
        paths.Resolve(target, operation.Directory) is { } path && paths.Resolve(content.Path, operation.Directory) is { } origin &&
        RecordedPaths.ComparisonKey(path) == RecordedPaths.ComparisonKey(origin);
}

// The content of a file that the script read. Modified content is an edited copy of that content.
internal sealed record PythonFileContent(string Path, bool Modified);

// The variables of a Python script and the values of expressions over them. The scope evaluates only
// the literal subset that recorded helper scripts use. An unsupported expression has no value.
internal sealed class PythonScope(string[] argv)
{
    // Limits keep recognition fast on large or generated scripts.
    private const int MaxExpressionTokens = 160;
    private const int MaxLoopValues = 256;

    // What the scope knows about one variable: a text value, file content or rows of a list of tuples.
    private sealed record Binding(string? Value = null, PythonFileContent? Content = null, string?[][]? Rows = null);

    private readonly Dictionary<string, Binding> bindings = [];

    public PythonScope Nested() => new(argv);

    public PythonFileContent? ContentOf(string name) => Known(name).Content;

    public void SetValue(string name, string? value) => bindings[name] = new(value);

    public void Forget(string name) => bindings[name] = new();

    public void SetContent(string name, PythonFileContent content) => bindings[name] = Known(name) with
    {
        Content = content
    };

    // In `x = f(x)`, the content and rows of f(x) see the new text value of x and the old content and rows.
    public void Assign(string name, string[] expression)
    {
        bindings[name] = Known(name) with
        {
            Value = Value(expression)
        };
        bindings[name] = Known(name) with
        {
            Content = Content(expression),
            Rows = Rows(expression)
        };
    }

    // Binds a function parameter to an argument that the caller scope evaluates.
    public void BindArgument(string parameter, string[] argument, PythonScope caller) =>
        bindings[parameter] = new(caller.Value(argument), caller.Content(argument), caller.Rows(argument));

    public void CopyTo(string name, PythonScope target) => target.bindings[name] = Known(name);

    private Binding Known(string name) => bindings.GetValueOrDefault(name) ?? new();

    // The values that a `for` loop takes from `range(...)` or from a list, one row per iteration.
    public string?[][]? LoopRows(string[] iterable) => iterable is ["range", "(", .., ")"]
        ? PythonLiterals.Range(iterable, MaxLoopValues).Select(value => new string?[] { value }).ToArray()
        : Rows(iterable);

    private string?[][]? Rows(string[] expression)
    {
        if (expression is [var name])
            return Known(name).Rows;
        if (expression is not (["[", .., "]"] or ["(", .., ")"]))
            return null;
        var rows = Arguments(expression, 0, expression[^1]);
        if (expression[0] == "(" && rows is [var row] && expression[^2] != ",")
            return Rows(row);
        if (rows.Count > MaxLoopValues)
            return null;
        var values = rows.Select(row => row is ["(", .., ")"]
            ? Arguments(row, 0).Select(Value).ToArray()
            : new[] { Value(row) }).ToArray();
        return values.All(row => row.Length > 0 && row.All(value => value != null)) ? values : null;
    }

    public PythonFileContent? Content(string[] expression)
    {
        if (expression is [var name])
            return Known(name).Content;
        if (expression.Length is 0 or > MaxExpressionTokens)
            return null;
        var plus = TopLevelOperator(expression, "+");
        if (plus >= 0)
            return CombinedContent(expression, plus);
        if (EditedContent(expression) is { } edited)
            return edited with
            {
                Modified = true
            };
        return ReadContent(expression, MethodAtEnd(expression));
    }

    // The content that a slice, `re.sub` or a string method such as `strip` takes and changes.
    private PythonFileContent? EditedContent(string[] expression)
    {
        if (expression is [var sliced, "[", .. var range, "]"] &&
            TopLevelOperator(range, ":") >= 0 &&
            Known(sliced).Content is { } original)
            return original;
        if (expression is ["re", ".", "sub", "(", .., ")"] &&
            Arguments(expression, 3).ElementAtOrDefault(2) is { } input && Content(input) is { } subject)
            return subject;
        var method = MethodAtEnd(expression);
        return method >= 2 && expression[method] is "strip" or "rstrip" or "lstrip" or "replace"
            ? Content(expression[..(method - 1)])
            : null;
    }

    private PythonFileContent? CombinedContent(string[] expression, int plus)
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

    private PythonFileContent? ReadContent(string[] expression, int method)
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

    public string? Value(string[] t)
    {
        if (t.Length == 0 || t.Length > MaxExpressionTokens)
            return null;
        if (t.Length == 1)
            return PythonLiterals.Text(t[0], Value) ?? Known(t[0]).Value;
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
}

// Values that Python source writes directly: string literals and `range(...)` calls with number arguments.
internal static class PythonLiterals
{
    // The text of a string literal token. An f-string takes the values of its placeholders from `evaluate`;
    // an f-string with a placeholder that has no value has no text.
    public static string? Text(string token, Func<string[], string?> evaluate)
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
            data = FillPlaceholders(data, evaluate);
            if (data.Contains('{'))
                return null;
        }
        return data.Replace(@"\\", @"\");
    }

    // Supports `{name}` and zero-padded numbers such as `{index:03d}`. A placeholder without a value becomes `{?}`.
    private static string FillPlaceholders(string data, Func<string[], string?> evaluate) =>
        Regex.Replace(data, @"\{([^{}:!]+)(?::0([1-8])d)?\}", m =>
        {
            var value = evaluate(PythonStatements.Tokens(m.Groups[1].Value));
            if (!m.Groups[2].Success)
                return value ?? "{?}";
            return int.TryParse(value, CultureInfo.InvariantCulture, out var number)
                ? number.ToString("D" + m.Groups[2].Value, CultureInfo.InvariantCulture) : "{?}";
        });

    // The numbers of `range(end)` or `range(start, end)`, or no numbers when the range is unknown or longer than the limit.
    public static string[] Range(string[] code, int limit)
    {
        var args = Arguments(code, 1);
        if (args.Count is < 1 or > 2 || args.Any(arg => arg.Length != 1 || !int.TryParse(arg[0], out _)))
            return [];
        var end = int.Parse(args[^1][0], CultureInfo.InvariantCulture);
        var start = args.Count == 1 ? 0 : int.Parse(args[0][0], CultureInfo.InvariantCulture);
        var count = (long)end - start;
        return count > 0 && count <= limit
            ? Enumerable.Range(start, (int)count).Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray()
            : [];
    }
}

// One logical line of a Python script: its indent and its tokens.
internal sealed record PythonStatement(int Indent, string[] Code);

// Splits a Python script into statements. Comments are dropped, a line break inside brackets
// continues the statement, and `;` separates statements on one line.
internal static class PythonStatements
{
    private const string StringToken = """(?:[frbFRB]{0,2})(?:'''[\s\S]*?'''|"{3}[\s\S]*?"{3}|'(?:\\.|[^'\\])*'|"(?:\\.|[^"\\])*")""";
    private static readonly Regex Token = new(StringToken + """|#[^\n]*|\r?\n[ \t]*|[\w]+|[^\s]""");

    public static string[] Tokens(string text) => Token.Matches(text).Select(match => match.Value).ToArray();

    public static List<PythonStatement> Read(string source)
    {
        var reader = new StatementReader();
        foreach (Match token in Token.Matches(source))
            reader.Add(token.Value);
        reader.Finish();
        return reader.Statements;
    }

    // The statements at the indent of the first statement of a block, without nested blocks.
    public static string[][] Direct(List<PythonStatement> body) => body.Count == 0 ? [] :
        body.Where(item => item.Indent == body[0].Indent).Select(item => item.Code).ToArray();

    private sealed class StatementReader
    {
        private readonly List<string> statement = [];
        private int indent;
        private int depth;
        public List<PythonStatement> Statements { get; } = [];

        public void Add(string token)
        {
            if (token.StartsWith('#'))
                return;
            if (token.StartsWith('\n') || token.StartsWith('\r'))
                AddLineBreak(token);
            else if (token == ";" && depth == 0)
                Finish();
            else
                AddCode(token);
        }

        public void Finish()
        {
            if (statement.Count == 0)
                return;
            Statements.Add(new(indent, statement.ToArray()));
            statement.Clear();
        }

        private void AddLineBreak(string token)
        {
            if (depth != 0)
                return;
            Finish();
            indent = token.TrimStart('\r', '\n').Length;
        }

        private void AddCode(string token)
        {
            statement.Add(token);
            if (token is "(" or "[" or "{")
                depth++;
            if (token is ")" or "]" or "}")
                depth = Math.Max(0, depth - 1);
        }
    }
}

// A call in a statement: the statement tokens, the position of the called name and the arguments.
internal sealed record PythonCall(string[] Tokens, int Name, List<string[]> Arguments)
{
    public string Method => Tokens[Name];
}

// Finds brackets, operators and calls in the tokens of one Python statement.
internal static class PythonTokens
{
    // The comma-separated arguments after the opening bracket at `open`, up to the matching closing bracket.
    public static List<string[]> Arguments(string[] tokens, int open, string closing = ")")
    {
        var args = new List<string[]>();
        var start = open + 1;
        var depth = 0;
        for (var i = start; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (depth != 0 || token != "," && token != closing)
            {
                depth += Nesting(token);
                continue;
            }
            if (i > start)
                args.Add(tokens[start..i]);
            start = i + 1;
            if (token == closing)
                break;
        }
        return args;
    }

    private static int Nesting(string token) => token switch
    {
        "(" or "[" or "{" => 1,
        ")" or "]" or "}" => -1,
        _ => 0
    };

    // The last position of the operator outside all brackets, or -1.
    public static int TopLevelOperator(string[] expression, string operation)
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

    // The last `+` or `/` outside parentheses, or -1.
    public static int JoinOperator(string[] tokens)
    {
        var depth = 0;
        for (int i = tokens.Length - 1; i >= 0; i--)
        {
            if (tokens[i] == ")")
                depth++;
            else if (tokens[i] == "(")
                depth--;
            else if (depth == 0 && tokens[i] is "+" or "/")
                return i;
        }
        return -1;
    }

    // The position of the method name in an expression that ends with a method call, such as `text.strip()`, or -1.
    public static int MethodAtEnd(string[] expression)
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

    // The position of the method name in a call on the result of the call at `paren`, such as `open(p).read()`, or -1.
    public static int MethodAfterCall(string[] tokens, int paren)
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

    // The first token of the receiver that ends at `end`, including `Path` in `Path(...)`.
    public static int ReceiverStart(string[] tokens, int end)
    {
        if (tokens[end] != ")")
            return end;
        var start = end;
        var level = 1;
        while (start > 0 && level > 0)
        {
            start--;
            level += tokens[start] == "(" ? -1 : tokens[start] == ")" ? 1 : 0;
        }
        return start > 0 && tokens[start - 1] == "Path" ? start - 1 : start;
    }
}
