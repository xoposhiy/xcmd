// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

internal sealed class EmbeddedScripts(RecordedPaths paths)
{
    private readonly Dictionary<string, string> saved = new(paths.Comparer);
    private readonly HashSet<string> updated = new(paths.Comparer);

    internal void Finish(FileEvidence evidence)
    {
        foreach (var item in evidence.Items.Where(e => e.Action.HasFlag(FileAction.Edit)))
        {
            if (!updated.Contains(item.Path)) saved.Remove(item.Path);
            if (item.Destination != null) saved.Remove(item.Destination);
        }
        updated.Clear();
    }

    internal void Observe(ShellCommand c, string output, FileEvidence evidence)
    {
        string? Key(string path) => paths.File(path, c.Directory);
        void Add(string p, FileAction a) => evidence.Record(p, a, cwd: c.Directory);
        if (c.Is("cat") && c.After(">") is { } target && Key(target) is { } name && name.EndsWith(".py") && c.Body != null)
        {
            Save(name, c.Body);
            return;
        }
        if (c.Is("sed") && c.Args.Contains("-i") && c.Args.LastOrDefault() is { } edited && Key(edited) is { } key && saved.TryGetValue(key, out var old))
        {
            var edit = Regex.Match(c.After("-i") ?? "", @"^s/([^/]*)/([^/]*)/$");
            if (edit.Success && SedPattern(edit.Groups[1].Value) is { } pattern && !edit.Groups[2].Value.Contains('&'))
            {
                var replacement = edit.Groups[2].Value.Replace(@"\n", "\n");
                var expression = new Regex(pattern);
                Save(key, string.Join('\n', old.Split('\n').Select(l => expression.Replace(l, _ => replacement, 1))));
            }
            else saved.Remove(key);
            return;
        }
        JavaScript(c, output, Add);
        if (!c.Is("python", "python3", "py") || output.Contains("Traceback (most recent call last)")) return;
        var source = c.Body ?? c.After("-c");
        var argv = c.Args.SkipWhile(a => a == "-u").ToArray();
        if (source == null && argv.Length > 0 && Key(argv[0]) is { } script) saved.TryGetValue(script, out source);
        if (source == null) return;
        new PythonFileExpressions(argv, Add, ShellSyntax.Visible(output)).Analyze(source, output);
        if (c.Body != null && source.Contains(".replace(")) CopyScript(source, Key);
    }

    private static void JavaScript(ShellCommand c, string output, Action<string, FileAction> Add)
    {
        if (c.Is("node"))
        {
            var js = c.After("-e", "--eval") ?? c.Body ?? "";
            foreach (Match m in Regex.Matches(js, """\b(readFileSync|writeFileSync|require|saveAs)\(\s*['"]([^$'"]+)['"]"""))
            {
                var path = m.Groups[2].Value;
                if (ShellSyntax.FileLike(path)) Add(path, m.Groups[1].Value switch
                {
                    "writeFileSync" or "saveAs" => FileAction.Edit,
                    "readFileSync" when js.Contains("console.log") && ShellSyntax.Visible(output) => FileAction.Read,
                    _ => FileAction.Locate
                });
            }
        }
    }

    private void Save(string key, string source)
    {
        if (source.Length <= 131072) saved[key] = source;
        else saved.Remove(key);
        updated.Add(key);
    }

    private void CopyScript(string source, Func<string, string?> key)
    {
        var variables = new Dictionary<string, string>();
        foreach (var tokens in PythonFileExpressions.TopLevelStatements(source))
        {
            if (tokens is [var binding, "=", .. var expression])
            {
                var value = CopyValue(expression, variables, key);
                if (value == null) variables.Remove(binding);
                else variables[binding] = value;
            }
            else if (tokens is ["open", "(", var file, ",", var mode, ")", ".", "write", "(", var variable, ")"] &&
                PythonFileExpressions.StringValue(mode) == "w" && ScriptKey(file, key) is { } target && variables.TryGetValue(variable, out var content))
                Save(target, content);
        }
    }

    private static string? SedPattern(string pattern)
    {
        if (pattern.Length == 0 || Regex.IsMatch(pattern, @"(?<!\\)\*|[\[\]$]|\\(?!\*)")) return null;
        var anchor = pattern.StartsWith('^');
        if (anchor) pattern = pattern[1..];
        return (anchor ? "^" : "") + Regex.Escape(pattern.Replace(@"\*", "*")).Replace(@"\.", ".");
    }

    private string? CopyValue(string[] tokens, Dictionary<string, string> variables, Func<string, string?> key)
    {
        string? value;
        int offset;
        if (tokens is ["open", "(", var file, ")", ".", "read", "(", ")", ..])
        {
            value = ScriptKey(file, key) is { } name ? saved.GetValueOrDefault(name) : null;
            offset = 8;
        }
        else if (tokens.Length > 0) { value = variables.GetValueOrDefault(tokens[0]); offset = 1; }
        else return null;
        for (; offset < tokens.Length; offset += 7)
        {
            if (tokens.Length - offset < 7 || tokens[offset..(offset + 7)] is not [".", "replace", "(", var before, ",", var after, ")"]) return null;
            value = Replace(value, before, after);
        }
        return value;
    }

    private static string? ScriptKey(string token, Func<string, string?> key) =>
        PythonFileExpressions.StringValue(token) is { } path && path.EndsWith(".py") ? key(path) : null;

    private static string? Replace(string? body, string oldToken, string newToken)
    {
        var before = PythonFileExpressions.StringValue(oldToken);
        var after = PythonFileExpressions.StringValue(newToken);
        if (body == null || string.IsNullOrEmpty(before) || after == null) return null;
        var count = body.Split(before).Length - 1;
        return body.Length + (long)count * (after.Length - before.Length) <= 131072 ? body.Replace(before, after) : null;
    }

    internal void ObserveLoops(FileActionCall call, FileEvidence evidence)
    {
        foreach (var iteration in ShellLoops.Iterations(call))
        {
            if (iteration.OutputPath.Length > 0) evidence.Record(iteration.OutputPath, FileAction.Edit);
            if (iteration.Read) evidence.Record(iteration.OutputPath, FileAction.Read);
            var args = iteration.Invocation;
            if (args.Length >= 2) Observe(new(args[0], args[1..], evidence.Directory, null, ""), call.Output, evidence);
        }
    }
}
