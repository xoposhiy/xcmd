// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Shell.Parsing;

internal static class ShellPipes
{
    private static readonly Regex RedirectOutput = new(@"^(?:1)?>+?$");

    // The command output goes to a file or to a command that does not print it.
    public static bool HidesOutput(List<ShellCommand> commands, ShellCommand operation)
    {
        if (RedirectsOutput(operation))
            return true;
        for (var index = commands.IndexOf(operation); index >= 0 && index + 1 < commands.Count && commands[index].Separator == "|"; index++)
            if (RedirectsOutput(commands[index + 1]) ||
                commands[index + 1].Is("out-null", "measure-object", "convertfrom-json", "set-content", "add-content", "out-file", "wc"))
                return true;
        return false;
    }

    // The command only shortens or reformats the output of the previous pipe stage.
    public static bool FiltersPreviousOutput(List<ShellCommand> commands, int index) =>
        index > 0 && commands[index - 1].Separator == "|" && IsOutputFilter(commands[index]);

    public static bool IsOutputFilter(ShellCommand c)
    {
        if (c.Is("out-string"))
            return true;
        if (c.Is("select-object"))
            return !c.Args.Contains("-InputObject", StringComparer.OrdinalIgnoreCase);
        if (c.Is("foreach-object", "%"))
            return c.Args is [var value] && value.Equals("Line", StringComparison.OrdinalIgnoreCase);
        if (c.Is("sed"))
            return c.Args is ["-n", var range] && Regex.IsMatch(range, @"^[\d,$]+p$");
        if (c.Is("cut"))
            return c.Args is [var columns] && Regex.IsMatch(columns, @"^-c[\d,-]+$");
        return c.Is("head", "tail") && HasOnlyLineLimit(c.Args);
    }

    private static bool HasOnlyLineLimit(string[] args) =>
        args is [] || args is ["-n" or "--lines", var count] && int.TryParse(count, out _) ||
        args is [var limit] && limit.StartsWith('-') && int.TryParse(limit, out _);

    private static bool RedirectsOutput(ShellCommand operation) => operation.Args.Any(arg => RedirectOutput.IsMatch(arg));
}
