// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

// Reads a PowerShell script line by line to follow path variables and simple functions.
internal sealed class PowerShellScriptScan
{
    private sealed record Function(string[] Parameters, string[] Body);
    private readonly PowerShellVariables variables;
    private readonly Dictionary<string, Function> functions;
    private readonly ShellResult result;
    private readonly FileActionEvidence evidence;

    private PowerShellScriptScan(PowerShellVariables variables, Dictionary<string, Function> functions, ShellResult result,
        FileActionEvidence evidence)
    {
        this.variables = variables;
        this.functions = functions;
        this.result = result;
        this.evidence = evidence;
    }

    private string Directory => evidence.Directory ?? "";

    internal static void Observe(ShellInput input, ShellResult result, FileActionEvidence evidence)
    {
        if (!Regex.IsMatch(input.Command, @"Join-Path|\[\s*(?:System\.)?IO\.File\]|\bStart-Process\b|\(Get-Content\b", RegexOptions.IgnoreCase)) return;
        var source = Regex.Replace(input.Command, """(?ms)@(['"])[ \t]*\r?\n.*?^[ \t]*\1@""", "");
        var lines = source.Replace("\r", "").Split('\n');
        new PowerShellScriptScan(new(), new(StringComparer.OrdinalIgnoreCase), result, evidence).Scan(lines, allowCalls: true);
    }

    private void Scan(string[] lines, bool allowCalls)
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
            FileOperands(line);
            var invocation = Regex.Match(expr, @"^([\w-]+)((?:\s+" + PowerShellVariables.Atom + ")+)$");
            if (allowCalls && invocation.Success && functions.TryGetValue(invocation.Groups[1].Value, out var function))
                ScanCall(function, invocation.Groups[2].Value);
            if (assignment.Success) variables.AssignExpression(assignment.Groups[1].Value, expr, Directory);
        }
    }

    private void ScanCall(Function function, string arguments)
    {
        var args = Regex.Matches(arguments, PowerShellVariables.Atom).Select(m => variables.Expand(m.Value, Directory)).ToArray();
        if (args.Length != function.Parameters.Length) return;
        var nested = new PowerShellScriptScan(variables.Copy(), functions, result, evidence);
        for (var p = 0; p < args.Length; p++) nested.variables.Set(function.Parameters[p], args[p]);
        nested.Scan(function.Body, allowCalls: false);
    }

    private void FileOperands(string line)
    {
        void Capture(string pattern, Func<Match, FileAction?> action)
        {
            foreach (Match m in Regex.Matches(line, pattern, RegexOptions.IgnoreCase))
                if (variables.Expand(m.Groups[^1].Value, Directory) is { } path) evidence.Record(path, action(m));
        }
        Capture(@"^\[(?:System\.)?IO\.File\]::WriteAll(?:Text|Bytes)\(\s*([^,]+),", _ => result.Write(FileAction.WriteFull));
        Capture(@"^\[(?:System\.)?IO\.File\]::AppendAll(?:Text|Lines)\(\s*([^,]+),", _ => result.Write(FileAction.WritePart));
        if (Regex.IsMatch(line, @"^(?:\$\w+\s*=\s*)?Start-Process\b", RegexOptions.IgnoreCase))
            foreach (var command in ShellSyntax.Parse(line, Directory, evidence.Paths))
                PowerShellProcesses.Observe(command, variables, result, evidence);
        if (Regex.IsMatch(line, @"^(?:&\s+)?go\s+.*\bbuild\b", RegexOptions.IgnoreCase))
            Capture(@"(?:\s-o\s+|\s\d?>\s*)(" + PowerShellVariables.Atom + ")", _ => result.Write(FileAction.WriteFull));
        if (line.StartsWith("Copy-Item ", StringComparison.OrdinalIgnoreCase))
            Capture(@"-(LiteralPath|Path|Destination)\s+(" + PowerShellVariables.Atom + ")", _ => null);
        Capture(@"\b(Get-Content|Set-Content|Test-Path|Get-FileHash)\s+(?:-[\w]+\s+)*(\(Join-Path\s+[^)]+\))",
            m => m.Groups[1].Value.ToLowerInvariant() switch { "get-content" => result.DiagnosticOnly ? null : FileAction.ReadPart, "set-content" => result.Write(FileAction.WriteFull), _ => null });
        Capture(@"\(Get-Content\s+(?:-LiteralPath\s+)?(" + PowerShellVariables.Atom + @")\)\s*-(?:c|i)?replace.*\|\s*Set-Content\b",
            _ => null);
        Capture(@"-OutFile\s+(\$\w+)", _ => result.Write(FileAction.WriteFull));
    }
}
