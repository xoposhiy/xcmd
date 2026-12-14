// @implements agent-session-file-actions

using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Commands;

// Commands that print file content: cat, Get-Content, head, tail, sed and similar.
internal static class ReadCommands
{
    public static bool IsRead(ShellCommand c) => c.Is("cat", "gc", "get-content", "type", "head", "tail", "more", "bat", "sed");

    public static IEnumerable<string> ReadTargets(ShellCommand c, PowerShellVariables? variables = null) =>
        Targets(c, CommandArguments.FileOperands(c, variables));

    public static bool ReadsWholeFile(ShellCommand c) => PrintsWholeFiles(c) &&
        !c.Args.Intersect(["-head", "-totalcount", "-tail", "-first", "-last"], StringComparer.OrdinalIgnoreCase).Any();

    public static List<RecognizedFile> Recognize(ShellCommand c, string[] operands, List<ShellCommand> commands, ShellResult result,
        RecordedPaths paths)
    {
        var files = new List<RecognizedFile>();
        var edits = c.Is("sed") && c.Args.Any(arg => arg == "-i" || arg.StartsWith("--in-place"));
        var targets = Targets(c, operands).ToArray();
        var whole = ReadsWholeFile(c) || targets.Length == 1 && DeliveredBelowLineLimit(c, commands, result);
        foreach (var target in targets)
        {
            var action = edits ? result.ClassifyWrite(FileAction.WritePart) : result.ClassifyRead(c, target, whole);
            if (paths.ToRecognizedFile(target, action, c.Directory) is { } file)
                files.Add(file);
        }
        return files;
    }

    private static bool PrintsWholeFiles(ShellCommand c) => c.Is("cat", "gc", "get-content", "type");

    private static IEnumerable<string> Targets(ShellCommand c, IEnumerable<string> operands)
    {
        var script = SedScript(c);
        return operands.Where(path => path != script && IsTarget(c, path));
    }

    // Without -e or -f, the first positional value of sed is its script, for example `/^start/,/^end/p`.
    private static string? SedScript(ShellCommand c) =>
        c.Is("sed") && c.FindOptionValue("-e", "--expression", "-f", "--file") == null
            ? CommandArguments.PositionalValues(c).FirstOrDefault()
            : null;

    private static bool IsTarget(ShellCommand c, string path) =>
        PrintsWholeFiles(c) || RecordedPaths.LooksLikeFile(path) || CommandArguments.IsExplicitPath(path);

    // A file shorter than the requested line limit was delivered in full.
    private static bool DeliveredBelowLineLimit(ShellCommand operation, List<ShellCommand> commands, ShellResult result)
    {
        var output = result.Output;
        if (!result.Complete || commands.Count != 1 || !ShellSyntax.HasOutput(output))
            return false;
        var limit = LineLimit(operation);
        if (limit == null || !limit.All(char.IsAsciiDigit) || !int.TryParse(limit, out var count))
            return false;
        if (operation.Args.Any(arg => arg.StartsWith("-c", StringComparison.Ordinal) || arg.StartsWith("--bytes") ||
            arg.Equals("-Delimiter", StringComparison.OrdinalIgnoreCase)))
            return false;
        var lines = output.Count(character => character == '\n') + (output.EndsWith('\n') ? 0 : 1);
        return lines < count;
    }

    private static string? LineLimit(ShellCommand operation)
    {
        if (operation.Is("head", "tail"))
            return operation.FindOptionValue("-n", "--lines") ?? operation.Args.FirstOrDefault(arg =>
                arg.Length > 1 && arg[0] == '-' && arg.Skip(1).All(char.IsAsciiDigit))?[1..];
        return operation.Is("get-content", "gc", "cat", "type")
            ? operation.FindOptionValue("-Head", "-TotalCount", "-Tail", "-First", "-Last")
            : null;
    }
}
