// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

// `$text = Get-Content file` reads nothing visible until a later command prints `$text`.
internal sealed class PowerShellVariableReads(List<ShellCommand> commands, ShellResult result, FileActionEvidence evidence)
{
    private readonly Dictionary<string, BoundRead> reads = new(StringComparer.OrdinalIgnoreCase);
    private sealed record BoundRead(string[] Paths, string Directory, bool Whole);

    internal PowerShellVariables Variables { get; } = new();

    internal void Observe(ShellCommand c)
    {
        if (!c.Name.StartsWith('$') || c.Args.FirstOrDefault() != "=")
        {
            ObservePrintedValue(c);
            return;
        }
        var args = c.Args.Skip(1).ToArray();
        var name = c.Name.TrimStart('$');
        Variables.Assign(name, args, c.Directory);
        reads.Remove(name);
        if (args.Length < 2 ||
            !args[0].TrimStart('(').Equals("Get-Content", StringComparison.OrdinalIgnoreCase)) return;
        if (c.Separator == "|" && !ConvertsReadToJsonObject(c)) return;
        var tail = args[1..];
        if (args[0].StartsWith('('))
        {
            var last = Array.FindIndex(tail, word => word.Contains(')'));
            if (last < 0 || !Regex.IsMatch(tail[last], @"\)(?:\.Trim\(\))?$", RegexOptions.IgnoreCase)) return;
            tail = tail[..(last + 1)];
            tail[^1] = tail[^1].Split(')', 2)[0];
        }
        var read = c with { Name = "Get-Content", Args = tail };
        var paths = ReadCommands.Targets(read, Variables).ToArray();
        foreach (var path in paths) evidence.Record(path, cwd: c.Directory);
        Variables.Set(name, null);
        reads[name] = new(paths, c.Directory, c.Separator != "|" && ReadCommands.WholeRead(read));
    }

    private bool ConvertsReadToJsonObject(ShellCommand c) =>
        commands.ElementAtOrDefault(commands.IndexOf(c) + 1) is { Separator: not "|" } next &&
        next.Is("ConvertFrom-Json") && !next.Args.Contains("-InputObject", StringComparer.OrdinalIgnoreCase);

    private void ObservePrintedValue(ShellCommand c)
    {
        var expression = c.Is("write-output") && c.Args is [var argument] ? argument :
            c.Args.Length == 0 ? c.Name : "";
        var variable = Regex.Match(expression, @"^\$(\w+)(?<projection>\[.+\]|(?:\.\w+)+)?(?:\.Trim\(\))?$", RegexOptions.IgnoreCase);
        if (!variable.Success || !reads.TryGetValue(variable.Groups[1].Value, out var read) || !ShellSyntax.Visible(result.Output)) return;
        foreach (var path in read.Paths)
            evidence.Record(path, result.Read(c, path, read.Whole && !variable.Groups["projection"].Success), cwd: read.Directory);
    }
}
