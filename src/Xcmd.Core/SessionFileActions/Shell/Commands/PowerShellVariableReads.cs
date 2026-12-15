// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Commands;

// `$text = Get-Content file` reads nothing visible until a later command prints `$text`.
internal sealed class PowerShellVariableReads(List<ShellCommand> commands, ShellResult result, RecordedPaths paths)
{
    private readonly Dictionary<string, BoundRead> reads = new(StringComparer.OrdinalIgnoreCase);
    private sealed record BoundRead(string[] Paths, string Directory, bool Whole);

    public PowerShellVariables Variables { get; } = new();

    // Tracks the variables that the command assigns and returns the files that the command reads or prints.
    public List<RecognizedFile> Recognize(ShellCommand c)
    {
        var files = new List<RecognizedFile>();
        if (!c.Name.StartsWith('$') || c.Args.FirstOrDefault() != "=")
        {
            RecognizePrintedVariable(c, files);
            return files;
        }
        var args = c.Args.Skip(1).ToArray();
        var name = c.Name.TrimStart('$');
        AssignVariable(c, name, args);
        reads.Remove(name);
        BindContentRead(c, name, args, files);
        return files;
    }

    private void AssignVariable(ShellCommand c, string name, string[] args)
    {
        if (c.Separator != "|" && args is [var command, var option, var item] &&
            command.Equals("Get-Item", StringComparison.OrdinalIgnoreCase) &&
            option.Equals("-LiteralPath", StringComparison.OrdinalIgnoreCase))
        {
            var path = Variables.Expand(item, c.Directory);
            Variables.Set(name, path == null ? null : paths.Resolve(path, c.Directory));
        }
        else
            Variables.Assign(name, args, c.Directory);
    }

    private void BindContentRead(ShellCommand c, string name, string[] args, List<RecognizedFile> files)
    {
        if (args.Length < 2 ||
            !args[0].TrimStart('(').Equals("Get-Content", StringComparison.OrdinalIgnoreCase))
            return;
        if (c.Separator == "|" && !ConvertsReadToJsonObject(c))
            return;
        var tail = args[1..];
        if (args[0].StartsWith('('))
        {
            var last = Array.FindIndex(tail, word => word.Contains(')'));
            if (last < 0 || !Regex.IsMatch(tail[last], @"\)(?:\.Trim\(\))?$", RegexOptions.IgnoreCase))
                return;
            tail = tail[..(last + 1)];
            tail[^1] = tail[^1].Split(')', 2)[0];
        }
        var read = c with
        {
            Name = "Get-Content",
            Args = tail
        };
        var targets = ReadCommands.ReadTargets(read, Variables).ToArray();
        foreach (var target in targets)
            if (paths.ToRecognizedFile(target, null, c.Directory) is { } file)
                files.Add(file);
        Variables.Set(name, null);
        reads[name] = new(targets, c.Directory, c.Separator != "|" && ReadCommands.ReadsWholeFile(read));
    }

    private bool ConvertsReadToJsonObject(ShellCommand c) =>
        commands.ElementAtOrDefault(commands.IndexOf(c) + 1) is { Separator: not "|" } next &&
        next.Is("ConvertFrom-Json") && !next.Args.Contains("-InputObject", StringComparer.OrdinalIgnoreCase);

    private void RecognizePrintedVariable(ShellCommand c, List<RecognizedFile> files)
    {
        var expression = c.Is("write-output") && c.Args is [var argument] ? argument :
            c.Args.Length == 0 ? c.Name : "";
        var variable = Regex.Match(expression, @"^\$(\w+)(?<projection>\[.+\]|(?:\.\w+)+)?(?:\.Trim\(\))?$", RegexOptions.IgnoreCase);
        if (!variable.Success || !reads.TryGetValue(variable.Groups[1].Value, out var read) || !ShellSyntax.HasOutput(result.Output))
            return;
        foreach (var path in read.Paths)
        {
            var action = result.ClassifyRead(c, path, read.Whole && !variable.Groups["projection"].Success);
            if (paths.ToRecognizedFile(path, action, read.Directory) is { } file)
                files.Add(file);
        }
    }
}
