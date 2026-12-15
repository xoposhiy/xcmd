// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Commands;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Scripts.PowerShell;

// Reads a PowerShell script line by line to follow path variables and simple functions.
internal sealed class PowerShellScriptScan
{
    private sealed record Function(string[] Parameters, string[] Body);
    private readonly PowerShellVariables variables;
    private readonly Dictionary<string, Function> functions;
    private readonly ShellResult result;
    private readonly RecordedPaths paths;
    private readonly List<RecognizedFile> files;
    // Variables that hold the content of a file, by variable name.
    private readonly Dictionary<string, string> contents = new(StringComparer.OrdinalIgnoreCase);

    private PowerShellScriptScan(ShellResult result, RecordedPaths paths)
    {
        variables = new();
        functions = new(StringComparer.OrdinalIgnoreCase);
        this.result = result;
        this.paths = paths;
        files = [];
    }

    // A scan of a function body sees a copy of the caller variables and adds files to the caller list.
    private PowerShellScriptScan(PowerShellScriptScan caller)
    {
        variables = caller.variables.Copy();
        functions = caller.functions;
        result = caller.result;
        paths = caller.paths;
        files = caller.files;
    }

    private string Directory => paths.WorkingDirectory;

    public static List<RecognizedFile> Recognize(ShellInput input, ShellResult result, RecordedPaths paths)
    {
        if (!Regex.IsMatch(input.Command, @"Join-Path|\[\s*(?:System\.)?IO\.File\]|\bStart-Process\b|\(Get-Content\b", RegexOptions.IgnoreCase))
            return [];
        var source = Regex.Replace(input.Command, """(?ms)@(['"])[ \t]*\r?\n.*?^[ \t]*\1@""", "");
        var lines = source.Replace("\r", "").Split('\n');
        var scan = new PowerShellScriptScan(result, paths);
        scan.Scan(lines, allowCalls: true);
        return scan.files;
    }

    private void Scan(string[] lines, bool allowCalls)
    {
        var scope = new Stack<bool>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (TryReadFunction(line, lines, scope, ref i))
                continue;

            var statement = ClassifyStatement(line, scope);
            if (statement == Statement.Skip)
                continue;
            if (statement == Statement.Stop)
                break;
            InspectStatement(line, allowCalls);
        }
    }

    private bool TryReadFunction(string line, string[] lines, Stack<bool> scope, ref int index)
    {
        var declaration = Regex.Match(line, @"^function\s+([\w-]+)\s*\(([^()]*)\)\s*\{$", RegexOptions.IgnoreCase);
        if (!declaration.Success)
            return false;
        var (end, balanced) = FindFunctionEnd(lines, index + 1);
        if (balanced && !scope.Contains(true))
            RegisterFunction(declaration, lines[(index + 1)..end]);
        index = end;
        return true;
    }

    private enum Statement
    {
        Skip, Stop, Inspect
    }

    private static Statement ClassifyStatement(string line, Stack<bool> scope)
    {
        var syntax = WithoutStringsOrComments(line);
        if (syntax.StartsWith('}') && scope.Count > 0)
            scope.Pop();
        if (syntax.EndsWith('{'))
        {
            scope.Push(!Regex.IsMatch(syntax, @"^(try|}\s*finally)\s*{", RegexOptions.IgnoreCase));
            return Statement.Skip;
        }
        if (scope.Contains(true) || syntax.Length == 0 || syntax.StartsWith('}'))
            return Statement.Skip;
        return Regex.IsMatch(syntax, @"^(return|throw|exit)\b", RegexOptions.IgnoreCase) ? Statement.Stop : Statement.Inspect;
    }

    private static string WithoutStringsOrComments(string line) => Regex.Replace(line, """'[^']*'|"[^"]*"|#.*""", "");

    private static (int End, bool Balanced) FindFunctionEnd(string[] lines, int start)
    {
        var depth = 1;
        for (var i = start; i < lines.Length; i++)
        {
            var code = WithoutStringsOrComments(lines[i]);
            depth += code.Count(c => c == '{') - code.Count(c => c == '}');
            if (depth <= 0)
                return (i, depth == 0);
        }
        return (lines.Length, false);
    }

    private void RegisterFunction(Match declaration, string[] body)
    {
        var parameters = Regex.Matches(declaration.Groups[2].Value, @"\$(\w+)").Select(match => match.Groups[1].Value).ToArray();
        functions[declaration.Groups[1].Value] = new(parameters, body);
    }

    private void InspectStatement(string line, bool allowCalls)
    {
        var assignment = Regex.Match(line, @"^\$(\w+)\s*=\s*(.+)");
        var expression = assignment.Success ? assignment.Groups[2].Value : line;
        RecognizeLine(line);
        var invocation = Regex.Match(expression, @"^([\w-]+)((?:\s+" + PowerShellVariables.ArgumentPattern + ")+)$");
        if (allowCalls && invocation.Success && functions.TryGetValue(invocation.Groups[1].Value, out var function))
            ScanCall(function, invocation.Groups[2].Value);
        if (!assignment.Success)
            return;
        var name = assignment.Groups[1].Value;
        variables.AssignExpression(name, expression, Directory);
        TrackContent(name, expression);
    }

    // `$s = [IO.File]::ReadAllText($p)` puts the content of the file in $s, and `$s = $s.Replace(a, b)` keeps it there.
    private void TrackContent(string name, string expression)
    {
        var read = Regex.Match(expression, @"^\[(?:System\.)?IO\.File\]::ReadAll(?:Text|Lines)\(\s*([^,)]+)|" +
            @"^Get-Content\s+(?:-Raw\s+)?(?:-(?:Literal)?Path\s+)?(" + PowerShellVariables.ArgumentPattern + @")(?:\s+-Raw)?\s*$", RegexOptions.IgnoreCase);
        var source = read.Success ? variables.Expand(read.Groups.Cast<Group>().Skip(1).First(group => group.Success).Value, Directory) : ContentIn(expression);
        if (source == null)
            contents.Remove(name);
        else
            contents[name] = source;
    }

    private string? ContentIn(string expression) => Regex.Matches(expression, @"\$(\w+)")
        .Select(m => contents.GetValueOrDefault(m.Groups[1].Value)).FirstOrDefault(path => path != null);

    // The written text comes from the content of the same file, so the call changes part of the file.
    private bool WritesOwnContent(string target, string text) =>
        variables.Expand(target.Trim(), Directory) is { } path && ContentIn(text) is { } source &&
        paths.Comparer.Equals(paths.Resolve(path, Directory), paths.Resolve(source, Directory));

    private void ScanCall(Function function, string arguments)
    {
        var args = Regex.Matches(arguments, PowerShellVariables.ArgumentPattern).Select(m => variables.Expand(m.Value, Directory)).ToArray();
        if (args.Length != function.Parameters.Length)
            return;
        var nested = new PowerShellScriptScan(this);
        for (var p = 0; p < args.Length; p++)
            nested.variables.Set(function.Parameters[p], args[p]);
        nested.Scan(function.Body, allowCalls: false);
    }

    private void RecognizeLine(string line)
    {
        void Capture(string pattern, Func<Match, FileAction?> action)
        {
            foreach (Match m in Regex.Matches(line, pattern, RegexOptions.IgnoreCase))
                if (variables.Expand(m.Groups[^1].Value, Directory) is { } path && paths.ToRecognizedFile(path, action(m)) is { } file)
                    files.Add(file);
        }
        Capture(@"^\[(?:System\.)?IO\.File\]::WriteAll(?:Text|Bytes|Lines)\(\s*([^,]+),", m => result.ClassifyWrite(
            WritesOwnContent(m.Groups[1].Value, line[(m.Index + m.Length)..]) ? FileAction.WritePart : FileAction.WriteFull));
        Capture(@"^\[(?:System\.)?IO\.File\]::AppendAll(?:Text|Lines)\(\s*([^,]+),", _ => result.ClassifyWrite(FileAction.WritePart));
        if (Regex.IsMatch(line, @"^(?:\$\w+\s*=\s*)?Start-Process\b", RegexOptions.IgnoreCase))
            foreach (var command in ShellSyntax.Parse(line, Directory, paths))
                files.AddRange(StartProcessCommand.Recognize(command, variables, result, paths));
        if (Regex.IsMatch(line, @"^(?:&\s+)?go\s+.*\bbuild\b", RegexOptions.IgnoreCase))
            Capture(@"(?:\s-o\s+|\s\d?>\s*)(" + PowerShellVariables.ArgumentPattern + ")", _ => result.ClassifyWrite(FileAction.WriteFull));
        if (line.StartsWith("Copy-Item ", StringComparison.OrdinalIgnoreCase))
            Capture(@"-(LiteralPath|Path|Destination)\s+(" + PowerShellVariables.ArgumentPattern + ")", _ => null);
        Capture(@"\b(Get-Content|Set-Content|Test-Path|Get-FileHash)\s+(?:-[\w]+\s+)*(\(Join-Path\s+[^)]+\))",
            m => m.Groups[1].Value.ToLowerInvariant() switch { "get-content" => result.DiagnosticOnly ? null : FileAction.ReadPart, "set-content" => result.ClassifyWrite(FileAction.WriteFull), _ => null });
        Capture(@"\(Get-Content\s+(?:-LiteralPath\s+)?(" + PowerShellVariables.ArgumentPattern + @")\)\s*-(?:c|i)?replace.*\|\s*Set-Content\b",
            _ => null);
        Capture(@"-OutFile\s+(\$\w+)", _ => result.ClassifyWrite(FileAction.WriteFull));
    }
}
