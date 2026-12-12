// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal sealed class PowerShellPaths
{
    private const string Atom = """(?:'[^']*'|"[^"]*"|\$[\w:.]+|[\w./\\:-]+)""";
    private readonly Dictionary<string, string?> values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BoundRead> reads = new(StringComparer.OrdinalIgnoreCase);
    private sealed record Function(string[] Parameters, string[] Body);
    private sealed record BoundRead(string[] Paths, string Directory, bool Whole);

    internal static IEnumerable<string> GroupPathExpressions(IEnumerable<string> arguments)
    {
        List<string>? expression = null;
        var depth = 0;
        foreach (var argument in arguments)
        {
            if (expression == null && !argument.StartsWith("(Join-Path", StringComparison.OrdinalIgnoreCase))
            {
                yield return argument;
                continue;
            }
            expression ??= [];
            expression.Add(argument.Any(char.IsWhiteSpace) ? "'" + argument + "'" : argument);
            depth += argument.Count(character => character == '(') - argument.Count(character => character == ')');
            if (depth > 0) continue;
            yield return string.Join(' ', expression);
            expression = null;
            depth = 0;
        }
    }

    internal string? Expand(string text, string directory)
    {
        text = text.Trim();
        if (Regex.IsMatch(text, @"^\(\s*Get-Location\s*\)(?:\.Path)?$", RegexOptions.IgnoreCase)) return directory;
        if (Regex.IsMatch(text, @"^\(\[(?:System\.)?IO\.Path\]::GetTempPath\(\)\)$", RegexOptions.IgnoreCase)) return "%TEMP%";
        var created = Regex.Match(text, @"^\(New-Item -ItemType Directory -Path (\(Join-Path .+\))\)\.FullName$", RegexOptions.IgnoreCase);
        if (created.Success) text = created.Groups[1].Value;
        if (text.StartsWith('(') && text.EndsWith(')')) text = text[1..^1].Trim();
        var join = Regex.Match(text, @"^Join-Path\s+(.+?)\s+(" + Atom + ")$", RegexOptions.IgnoreCase);
        if (join.Success)
            return JoinPath(join.Groups[1].Value, join.Groups[2].Value, directory);
        if (text.StartsWith('\'') && text.EndsWith('\'')) return text.Trim('\'');
        text = text.Trim('"');
        var result = Regex.Replace(text, @"\$\{([\w:.]+)\}|\$([\w:.]+)", m =>
        {
            var name = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            return name.StartsWith("env:", StringComparison.OrdinalIgnoreCase) ? "%" + name[4..].ToUpperInvariant() + "%" : values.GetValueOrDefault(name) ?? "$";
        });
        return result.Contains('$') ? null : result;
    }

    private string? JoinPath(string parent, string child, string directory)
    {
        var root = Expand(parent, directory);
        var name = Expand(child, directory);
        return root == null || name == null ? null : root.TrimEnd('/', '\\') + "/" + name;
    }

    internal void Bind(ShellCommand c, ShellResult result, FileActionEvidence evidence)
    {
        ObserveProcess(c, result, evidence);
        if (!c.Name.StartsWith('$') || c.Args.FirstOrDefault() != "=")
        {
            ObservePrintedValue(c, result, evidence);
            return;
        }
        var args = c.Args.Skip(1).ToArray();
        var name = c.Name.TrimStart('$');
        values[name] = BoundValue(args, c.Directory);
        reads.Remove(name);
        if (args.Length < 2 ||
            !args[0].TrimStart('(').Equals("Get-Content", StringComparison.OrdinalIgnoreCase)) return;
        if (c.Separator == "|" && !ConvertsReadToJsonObject(c, evidence.Shell!.Commands)) return;
        var tail = args[1..];
        if (args[0].StartsWith('('))
        {
            var last = Array.FindIndex(tail, word => word.Contains(')'));
            if (last < 0 || !Regex.IsMatch(tail[last], @"\)(?:\.Trim\(\))?$", RegexOptions.IgnoreCase)) return;
            tail = tail[..(last + 1)];
            tail[^1] = tail[^1].Split(')', 2)[0];
        }
        var read = c with { Name = "Get-Content", Args = tail };
        var paths = CommandOperands.ReadTargets(read, this).ToArray();
        foreach (var path in paths) evidence.Record(path, cwd: c.Directory);
        values[name] = null;
        reads[name] = new(paths, c.Directory, c.Separator != "|" && CommandOperands.WholeRead(read));
    }

    private string? BoundValue(string[] args, string directory) => args switch
    {
        [var literal] => Expand(literal, directory),
        [var command, var parent, var child] when command.Equals("Join-Path", StringComparison.OrdinalIgnoreCase) =>
            JoinPath(parent, child, directory),
        _ => BoundPath(string.Join(' ', args), directory)
    };

    private static bool ConvertsReadToJsonObject(ShellCommand c, List<ShellCommand> commands) =>
        commands.ElementAtOrDefault(commands.IndexOf(c) + 1) is { Separator: not "|" } next &&
        next.Is("ConvertFrom-Json") && !next.Args.Contains("-InputObject", StringComparer.OrdinalIgnoreCase);

    private void ObserveProcess(ShellCommand c, ShellResult result, FileActionEvidence evidence)
    {
        var args = c.Is("Start-Process", "saps") ? c.Args :
            c.Name.StartsWith('$') && c.Args is ["=", var name, .. var rest] &&
                name.Equals("Start-Process", StringComparison.OrdinalIgnoreCase) ? rest : null;
        if (args == null) return;
        var operands = GroupPathExpressions(args).ToArray();
        for (var index = 0; index + 1 < operands.Length; index++)
        {
            var option = operands[index].ToLowerInvariant();
            if (option is not ("-redirectstandardoutput" or "-redirectstandarderror" or "-redirectstandardinput" or "-filepath")) continue;
            var path = Expand(operands[index + 1], c.Directory);
            var action = option is "-redirectstandardoutput" or "-redirectstandarderror" ? result.Write(FileAction.WriteFull) : null;
            evidence.Record(path, action, c.Directory);
        }
    }

    private void ObservePrintedValue(ShellCommand c, ShellResult result, FileActionEvidence evidence)
    {
        var expression = c.Is("write-output") && c.Args is [var argument] ? argument :
            c.Args.Length == 0 ? c.Name : "";
        var variable = Regex.Match(expression, @"^\$(\w+)(?<projection>\[.+\]|(?:\.\w+)+)?(?:\.Trim\(\))?$", RegexOptions.IgnoreCase);
        if (!variable.Success || !reads.TryGetValue(variable.Groups[1].Value, out var read) || !ShellSyntax.Visible(result.Output)) return;
        foreach (var path in read.Paths)
            evidence.Record(path, result.Read(c, path, read.Whole && !variable.Groups["projection"].Success), cwd: read.Directory);
    }

    internal void ScanScript(ShellInput input, ShellResult result, FileActionEvidence evidence)
    {
        if (!Regex.IsMatch(input.Command, @"Join-Path|\[\s*(?:System\.)?IO\.File\]|\bStart-Process\b|\(Get-Content\b", RegexOptions.IgnoreCase)) return;
        var source = Regex.Replace(input.Command, """(?ms)@(['"])[ \t]*\r?\n.*?^[ \t]*\1@""", "");
        var lines = source.Replace("\r", "").Split('\n');
        new PowerShellPaths().Scan(lines, new(StringComparer.OrdinalIgnoreCase), evidence, result);
    }

    private void Scan(string[] lines, Dictionary<string, Function> functions, FileActionEvidence evidence, ShellResult result, bool allowCalls = true)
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
            FileOperands(line, evidence, result);
            var invocation = Regex.Match(expr, @"^([\w-]+)((?:\s+" + Atom + ")+)$");
            if (allowCalls && invocation.Success && functions.TryGetValue(invocation.Groups[1].Value, out var function))
            {
                var args = Regex.Matches(invocation.Groups[2].Value, Atom).Select(m => Expand(m.Value, evidence.Directory ?? "")).ToArray();
                if (args.Length == function.Parameters.Length)
                {
                    var nested = new PowerShellPaths();
                    foreach (var v in values) nested.values[v.Key] = v.Value;
                    for (int p = 0; p < args.Length; p++) nested.values[function.Parameters[p]] = args[p];
                    nested.Scan(function.Body, functions, evidence, result, false);
                }
            }
            if (assignment.Success) values[assignment.Groups[1].Value] = BoundPath(expr, evidence.Directory ?? "");
        }
    }

    private string? BoundPath(string expression, string directory)
    {
        if (Regex.IsMatch(expression, @"^(?:\(?Join-Path\b|\((?:Get-Location|New-Item|\[(?:System\.)?IO\.Path\]))", RegexOptions.IgnoreCase) ||
            Regex.IsMatch(expression, """^(?:'[^']*'|"[^"]*")$""") ||
            !expression.Any(char.IsWhiteSpace)) return Expand(expression, directory);
        return null;
    }

    private void FileOperands(string line, FileActionEvidence evidence, ShellResult result)
    {
        void Capture(string pattern, Func<Match, FileAction?> action)
        {
            foreach (Match m in Regex.Matches(line, pattern, RegexOptions.IgnoreCase))
                if (Expand(m.Groups[^1].Value, evidence.Directory ?? "") is { } path) evidence.Record(path, action(m));
        }
        Capture(@"^\[(?:System\.)?IO\.File\]::WriteAll(?:Text|Bytes)\(\s*([^,]+),", _ => result.Write(FileAction.WriteFull));
        Capture(@"^\[(?:System\.)?IO\.File\]::AppendAll(?:Text|Lines)\(\s*([^,]+),", _ => result.Write(FileAction.WritePart));
        if (Regex.IsMatch(line, @"^(?:\$\w+\s*=\s*)?Start-Process\b", RegexOptions.IgnoreCase))
            foreach (var command in ShellSyntax.Parse(line, evidence.Directory ?? "", evidence.Paths))
                ObserveProcess(command, result, evidence);
        if (Regex.IsMatch(line, @"^(?:&\s+)?go\s+.*\bbuild\b", RegexOptions.IgnoreCase))
            Capture(@"(?:\s-o\s+|\s\d?>\s*)(" + Atom + ")", _ => result.Write(FileAction.WriteFull));
        if (line.StartsWith("Copy-Item ", StringComparison.OrdinalIgnoreCase))
            Capture(@"-(LiteralPath|Path|Destination)\s+(" + Atom + ")", _ => null);
        Capture(@"\b(Get-Content|Set-Content|Test-Path|Get-FileHash)\s+(?:-[\w]+\s+)*(\(Join-Path\s+[^)]+\))",
            m => m.Groups[1].Value.ToLowerInvariant() switch { "get-content" => result.DiagnosticOnly ? null : FileAction.ReadPart, "set-content" => result.Write(FileAction.WriteFull), _ => null });
        Capture(@"\(Get-Content\s+(?:-LiteralPath\s+)?(" + Atom + @")\)\s*-(?:c|i)?replace.*\|\s*Set-Content\b",
            _ => null);
        Capture(@"-OutFile\s+(\$\w+)", _ => result.Write(FileAction.WriteFull));
    }
}
