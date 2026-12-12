// @implements agent-session-file-actions
namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

// Commands that print file content: cat, Get-Content, head, tail, sed and similar.
internal static class ReadCommands
{
    internal static bool IsRead(ShellCommand c) => c.Is("cat", "gc", "get-content", "type", "head", "tail", "more", "bat", "sed");

    internal static IEnumerable<string> Targets(ShellCommand c, PowerShellVariables? variables = null) =>
        CommandArguments.Operands(c, variables).Where(path => IsTarget(c, path));

    internal static bool WholeRead(ShellCommand c) => PrintsWholeFiles(c) &&
        !c.Args.Intersect(["-head", "-totalcount", "-tail", "-first", "-last"], StringComparer.OrdinalIgnoreCase).Any();

    internal static void Observe(ShellCommand c, string[] operands, List<ShellCommand> commands, ShellResult result,
        FileActionEvidence evidence)
    {
        var edits = c.Is("sed") && c.Args.Any(arg => arg == "-i" || arg.StartsWith("--in-place"));
        var paths = operands.Where(path => IsTarget(c, path)).ToArray();
        var whole = WholeRead(c) || paths.Length == 1 && DeliveredBelowLineLimit(c, commands, result);
        foreach (var path in paths)
            evidence.Record(path, edits ? result.Write(FileAction.WritePart) : result.Read(c, path, whole), c.Directory);
    }

    private static bool PrintsWholeFiles(ShellCommand c) => c.Is("cat", "gc", "get-content", "type");

    private static bool IsTarget(ShellCommand c, string path) =>
        PrintsWholeFiles(c) || RecordedPaths.LooksLikeFile(path) || CommandArguments.IsExplicitPath(path);

    // A file shorter than the requested line limit was delivered in full.
    private static bool DeliveredBelowLineLimit(ShellCommand operation, List<ShellCommand> commands, ShellResult result)
    {
        var output = result.Output;
        if (!result.Complete || commands.Count != 1 || !ShellSyntax.Visible(output)) return false;
        var limit = LineLimit(operation);
        if (limit == null || !limit.All(char.IsAsciiDigit) || !int.TryParse(limit, out var count)) return false;
        if (operation.Args.Any(arg => arg.StartsWith("-c", StringComparison.Ordinal) || arg.StartsWith("--bytes") ||
            arg.Equals("-Delimiter", StringComparison.OrdinalIgnoreCase))) return false;
        var lines = output.Count(character => character == '\n') + (output.EndsWith('\n') ? 0 : 1);
        return lines < count;
    }

    private static string? LineLimit(ShellCommand operation)
    {
        if (operation.Is("head", "tail"))
            return operation.After("-n", "--lines") ?? operation.Args.FirstOrDefault(arg =>
                arg.Length > 1 && arg[0] == '-' && arg.Skip(1).All(char.IsAsciiDigit))?[1..];
        return operation.Is("get-content", "gc", "cat", "type")
            ? operation.After("-Head", "-TotalCount", "-Tail", "-First", "-Last")
            : null;
    }
}
