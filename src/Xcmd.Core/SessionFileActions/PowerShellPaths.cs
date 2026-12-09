// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

internal sealed class PowerShellPaths
{
    private const string Atom = """(?:'[^']*'|"[^"]*"|\$[\w:.]+|[\w./\\:-]+)""";
    private readonly Dictionary<string, string?> values = new(StringComparer.OrdinalIgnoreCase);
    private sealed record Function(string[] Parameters, string[] Body);

    internal string? Expand(string text, string directory)
    {
        text = text.Trim();
        if (Regex.IsMatch(text, @"^\(\s*Get-Location\s*\)(?:\.Path)?$", RegexOptions.IgnoreCase)) return directory;
        if (Regex.IsMatch(text, @"^\(\[(?:System\.)?IO\.Path\]::GetTempPath\(\)\)$", RegexOptions.IgnoreCase)) return "%TEMP%";
        var created = Regex.Match(text, @"^\(New-Item -ItemType Directory -Path (\(Join-Path .+\))\)\.FullName$", RegexOptions.IgnoreCase);
        if (created.Success) text = created.Groups[1].Value;
        if (text.StartsWith('(') && text.EndsWith(')')) text = text[1..^1];
        var join = Regex.Match(text, @"^Join-Path\s+(.+?)\s+(" + Atom + ")$", RegexOptions.IgnoreCase);
        if (join.Success)
        {
            var parent = Expand(join.Groups[1].Value, directory);
            var child = Expand(join.Groups[2].Value, directory);
            return parent == null || child == null ? null : parent.TrimEnd('/', '\\') + "/" + child;
        }
        if (text.StartsWith('\'') && text.EndsWith('\'')) return text.Trim('\'');
        text = text.Trim('"');
        var result = Regex.Replace(text, @"\$\{([\w:.]+)\}|\$([\w:.]+)", m =>
        {
            var name = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            return name.StartsWith("env:", StringComparison.OrdinalIgnoreCase) ? "%" + name[4..].ToUpperInvariant() + "%" : values.GetValueOrDefault(name) ?? "$";
        });
        return result.Contains('$') ? null : result;
    }

    internal void Bind(ShellCommand c, FileActionCall call, FileEvidence evidence)
    {
        if (!call.Succeeded || !c.Name.StartsWith('$') || c.Args.FirstOrDefault() != "=") return;
        var args = c.Args.Skip(1).ToArray();
        if (args.Length == 0) return;
        var name = c.Name.TrimStart('$');
        values[name] = Expand(string.Join(' ', args), c.Directory);
        if (args[0].Equals("Get-Content", StringComparison.OrdinalIgnoreCase) && args.LastOrDefault() is { } target &&
            Regex.IsMatch(call.Command, @"(?:^|[;\n])\s*\$" + Regex.Escape(name) + @"\[", RegexOptions.IgnoreCase) && Expand(target, c.Directory) is { } path)
            evidence.Record(path, ShellSyntax.Visible(call.Output) ? FileAction.Read : FileAction.Locate, cwd: c.Directory);
    }

    internal void ScanScript(FileActionCall call, FileEvidence evidence)
    {
        if (!call.Command.Contains("Join-Path", StringComparison.OrdinalIgnoreCase)) return;
        var lines = call.Command.Replace("\r", "").Split('\n');
        if (!call.Succeeded)
        {
            var failure = Regex.Match(call.Output, @"(?m)^\s*(\d+)\s*\|");
            if (!failure.Success) return;
            lines = lines.Take(int.Parse(failure.Groups[1].Value) - 1).ToArray();
        }
        new PowerShellPaths().Scan(lines, new(StringComparer.OrdinalIgnoreCase), evidence, call.Output);
    }

    private void Scan(string[] lines, Dictionary<string, Function> functions, FileEvidence evidence, string output, bool allowCalls = true)
    {
        var scope = new Stack<bool>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            var syntax = Regex.Replace(line, """'[^']*'|"[^"]*"|#.*""", "");
            var declaration = Regex.Match(line, @"^function\s+([\w-]+)\s*\(([^()]*)\)\s*\{$", RegexOptions.IgnoreCase);
            if (declaration.Success)
            {
                var start = ++i;
                var depth = 1;
                for (; i < lines.Length; i++)
                {
                    var code = Regex.Replace(lines[i], """'[^']*'|"[^"]*"|#.*""", "");
                    depth += code.Count(c => c == '{') - code.Count(c => c == '}');
                    if (depth <= 0) break;
                }
                if (depth == 0 && !scope.Contains(true))
                    functions[declaration.Groups[1].Value] = new(Regex.Matches(declaration.Groups[2].Value, @"\$(\w+)").Select(m => m.Groups[1].Value).ToArray(), lines[start..i]);
                continue;
            }
            if (syntax.StartsWith('}') && scope.Count > 0) scope.Pop();
            if (syntax.EndsWith('{')) { scope.Push(!Regex.IsMatch(syntax, @"^(try|}\s*finally)\s*{", RegexOptions.IgnoreCase)); continue; }
            if (scope.Contains(true) || syntax.Length == 0 || syntax.StartsWith('}')) continue;
            if (Regex.IsMatch(syntax, @"^(return|throw|exit)\b", RegexOptions.IgnoreCase)) break;
            var assignment = Regex.Match(line, @"^\$(\w+)\s*=\s*(.+)");
            var expr = assignment.Success ? assignment.Groups[2].Value : line;
            FileOperands(line, evidence, output);
            var invocation = Regex.Match(expr, @"^([\w-]+)((?:\s+" + Atom + ")+)$");
            if (allowCalls && invocation.Success && functions.TryGetValue(invocation.Groups[1].Value, out var function))
            {
                var args = Regex.Matches(invocation.Groups[2].Value, Atom).Select(m => Expand(m.Value, evidence.Directory)).ToArray();
                if (args.Length == function.Parameters.Length)
                {
                    var nested = new PowerShellPaths();
                    foreach (var v in values) nested.values[v.Key] = v.Value;
                    for (int p = 0; p < args.Length; p++) nested.values[function.Parameters[p]] = args[p];
                    nested.Scan(function.Body, functions, evidence, output, false);
                }
            }
            if (assignment.Success) values[assignment.Groups[1].Value] = Expand(expr, evidence.Directory);
        }
    }

    private void FileOperands(string line, FileEvidence evidence, string output)
    {
        void Capture(string pattern, Func<Match, FileAction> action)
        {
            foreach (Match m in Regex.Matches(line, pattern, RegexOptions.IgnoreCase))
                if (Expand(m.Groups[^1].Value, evidence.Directory) is { } path) evidence.Record(path, action(m));
        }
        Capture(@"^\[(?:System\.)?IO\.File\]::WriteAll(?:Text|Bytes)\(\s*([^,]+),", _ => FileAction.Edit);
        if (line.Contains("Start-Process", StringComparison.OrdinalIgnoreCase))
            Capture(@"-(FilePath|RedirectStandardOutput|RedirectStandardError)\s+(\(Join-Path\s+[^)]+\)|" + Atom + ")", m => m.Groups[1].Value.Equals("FilePath", StringComparison.OrdinalIgnoreCase) ? FileAction.Execute : FileAction.Edit);
        if (Regex.IsMatch(line, @"^(?:&\s+)?go\s+.*\bbuild\b", RegexOptions.IgnoreCase))
            Capture(@"(?:\s-o\s+|\s\d?>\s*)(" + Atom + ")", _ => FileAction.Edit);
        if (line.StartsWith("Copy-Item ", StringComparison.OrdinalIgnoreCase))
            Capture(@"-(LiteralPath|Path|Destination)\s+(" + Atom + ")", m => m.Groups[1].Value.Equals("destination", StringComparison.OrdinalIgnoreCase) ? FileAction.Edit : FileAction.Locate);
        Capture(@"\b(Get-Content|Set-Content|Test-Path|Get-FileHash)\s+(?:-[\w]+\s+)*(\(Join-Path\s+[^)]+\))",
            m => m.Groups[1].Value.ToLowerInvariant() switch { "get-content" when ShellSyntax.Visible(output) => FileAction.Read, "set-content" => FileAction.Edit, _ => FileAction.Locate });
        Capture(@"-OutFile\s+(\$\w+)", _ => FileAction.Edit);
    }
}
