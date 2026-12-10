// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

internal sealed class CommandOperands(ShellCommand c, FileActionCall call, List<ShellCommand> commands, FileEvidence evidence,
    bool diagnosticOnly)
{
    private readonly List<string> operands = [];
    private readonly List<string> positional = [];
    private bool Ok => call.Succeeded;
    private void Add(string? path, FileAction act)
    {
        if (path != null) evidence.Record(path, act, cwd: c.Directory);
    }

    internal void Observe(PowerShellPaths vars)
    {
        Collect(vars);
        if (c.Is("cat", "gc", "get-content", "type", "head", "tail", "more", "bat", "sed")) Read();
        else if (c.Is("rg", "grep", "select-string", "sls")) Search();
        else if (c.Is("python", "python3", "py", "node", "bash", "sh", "pwsh", "powershell", "dotnet", "ruby", "perl", ".")) Interpreter();
        else if (Ok) ModifyOrLocate();
        if (Ok) Redirections();
    }

    private void Collect(PowerShellPaths vars)
    {
        var skip = false;
        foreach (var raw in c.Args)
        {
            if (skip) { skip = false; continue; }
            if (Regex.IsMatch(raw, @"^\d?>>?$") || raw.ToLowerInvariant() is "-encoding" or "-totalcount" or "-tail" or "-delimiter" or "-readcount")
            { skip = true; continue; }
            if (raw.StartsWith('-')) continue;
            var value = vars.Expand(raw, c.Directory);
            if (value == null) continue;
            positional.Add(value);
            if (ShellSyntax.FileLike(value)) operands.Add(value);
        }
    }

    private void Read()
    {
        var visible = HasVisibleOutput();
        var missing = MissingError(call.Output);
        if (SuppressedCompoundRead() || !Ok && (!visible || missing)) { return; }
        var files = c.Is("cat", "gc", "get-content", "type") ? positional.Where(IsLiteral) : operands;
        var action = visible && !PipedToSink() ? FileAction.Read : FileAction.Locate;
        if (c.Is("sed") && c.Args.Contains("-i")) { action = FileAction.Edit; }
        foreach (var file in files)
        {
            if (!missing || !ReportedMissing(file)) { Add(file, action); }
        }
    }

    private bool SuppressedCompoundRead() => c.Args.Contains("2>") && c.Args.Contains("/dev/null") && commands.Count(x => x.Separator != "|") > 1;

    private bool PipedToSink() => c.Separator == "|" && Regex.IsMatch(call.Command, @"\|\s*(measure-object|out-null|convertfrom-json)\b", RegexOptions.IgnoreCase);

    private bool HasVisibleOutput() => !diagnosticOnly && ShellSyntax.Visible(call.Output) &&
        !commands.Any(cmd => cmd.Is("echo") && cmd.Args is [var marker] && marker == call.Output.Trim());

    private static bool MissingError(string text) => Regex.IsMatch(text, "cannot find|no such file|not found", RegexOptions.IgnoreCase);

    private bool ReportedMissing(string file) => call.Output.Split('\n').Any(line =>
        line.Contains(file, StringComparison.OrdinalIgnoreCase) && MissingError(line));

    private void ModifyOrLocate()
    {
        if (c.Is("cp", "copy", "copy-item", "mv", "move-item", "rename-item") && operands.Count >= 2)
        {
            if (c.Is("mv", "move-item", "rename-item")) evidence.Move(operands[0], operands[^1], c.Directory);
            else { Add(operands[0], FileAction.Locate); Add(operands[^1], FileAction.Edit); }
        }
        else if (c.Is("mkdir", "new-item") && (c.Is("mkdir") || c.Args.Contains("Directory", StringComparer.OrdinalIgnoreCase)))
        {
            if (positional.Count > 0) evidence.Record(positional[^1], life: c.Args.Contains("-p") || c.Args.Contains("-Force", StringComparer.OrdinalIgnoreCase) ? Life.EnsureDirectory : Life.Directory, cwd: c.Directory);
        }
        else if (c.Is("set-content", "add-content", "out-file", "remove-item", "rm", "del", "touch", "tee", "new-item"))
        {
            Write();
        }
        else if ((c.Name.StartsWith("./") || c.Name.StartsWith(@".\") || c.Name.Replace('\\', '/').Contains('/') && ShellSyntax.FileLike(c.Name))) Add(c.Name, FileAction.Execute);
        else if (c.Is("get-item", "test-path", "get-filehash") && !call.Output.Trim().Equals("false", StringComparison.OrdinalIgnoreCase))
            foreach (var operand in operands) Add(operand, FileAction.Locate);
    }

    private void Write()
    {
        var remove = c.Is("rm", "del", "remove-item");
        var targets = c.Is("touch") || remove ? positional.Where(IsLiteral) : operands.Take(1);
        foreach (var target in targets) evidence.Record(target, FileAction.Edit, remove ? Life.Delete :
            c.Is("new-item") && !c.Args.Contains("-Force", StringComparer.OrdinalIgnoreCase) ? Life.Create : Life.None, c.Directory);
    }

    private void Interpreter()
    {
        if (!c.Args.Intersect(["-c", "-command", "-m", "-", "-e", "--check"], StringComparer.OrdinalIgnoreCase).Any() &&
            (c.Is("powershell", "pwsh") ? c.After("-File") ?? positional.FirstOrDefault() : positional.FirstOrDefault()) is { } entry && (c.Is(".") || ShellSyntax.FileLike(entry)) &&
            (!c.Is("dotnet") || entry.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) &&
            (Ok || Regex.IsMatch(call.Output, "Traceback|Exception|Assertion", RegexOptions.IgnoreCase)))
        {
            Add(entry, FileAction.Execute);

        }
        if (Ok && !c.Args.Intersect(["-c", "-Command", "-m", "-", "-e", "--check"]).Any())
            foreach (var file in operands) Add(file, FileAction.Locate);
    }

    private void Search()
    {
        if (c.Args.Length < 2 || !Ok || !ShellSyntax.FileLike(c.Args[^1])) return;
        var plain = c.Args.Where(a => !a.StartsWith('-')).ToArray();
        if (plain.Length < 2) return;
        var numbered = Regex.Matches(call.Output, @"(?m)^\s*\d+[:-]([^\r\n]*)").Select(m => m.Groups[1].Value);
        var singleSearch = commands.Count(cmd => cmd.Is("rg", "grep", "select-string", "sls") && cmd.Args.Length > 1 && ShellSyntax.FileLike(cmd.Args[^1])) == 1;
        var hit = plain.Length == 2 && numbered.Any(line => singleSearch || SearchTextMatches(line, plain[0]));
        Add(c.Args[^1], hit ? FileAction.Read : FileAction.Locate);
    }

    private bool SearchTextMatches(string line, string pattern)
    {
        var comparison = c.Args.Contains("-i") ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var alternatives = c.Is("grep") && !c.Args.Contains("-E") ? pattern.Split(@"\|") : pattern.Split('|');
        return alternatives.Any(p => p.Length > 0 && line.Contains(p, comparison));
    }

    private void Redirections()
    {
        if (c.Is("curl", "wget")) Add(c.After("-o", "--output", "--output-document"), FileAction.Edit);
        foreach (var arg in c.Args.Where(a => a.StartsWith("--filename="))) Add(arg[11..], FileAction.Edit);
        for (var i = 1; i < c.Args.Length; i++)
            if (Regex.IsMatch(c.Args[i - 1], @"^\d?>>?$") && c.Args[i] is not ("/dev/null" or "$null" or "nul") && IsLiteral(c.Args[i]))
                Add(c.Args[i], FileAction.Edit);
    }

    private static bool IsLiteral(string value) => value.Length > 0 && !value.StartsWith('-') && !value.StartsWith('$') &&
        !int.TryParse(value, out _) && value.IndexOfAny(['(', ')', '*', '|', '?', '=', '<', '>']) < 0;
}
