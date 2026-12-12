// @implements agent-session-file-actions
namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

// Start-Process names its executable and redirect files through options.
internal static class PowerShellProcesses
{
    internal static void Observe(ShellCommand c, PowerShellVariables variables, ShellResult result, FileActionEvidence evidence)
    {
        var args = c.Is("Start-Process", "saps") ? c.Args :
            c.Name.StartsWith('$') && c.Args is ["=", var name, .. var rest] &&
                name.Equals("Start-Process", StringComparison.OrdinalIgnoreCase) ? rest : null;
        if (args == null) return;
        var operands = PowerShellVariables.GroupPathExpressions(args).ToArray();
        for (var index = 0; index + 1 < operands.Length; index++)
        {
            var option = operands[index].ToLowerInvariant();
            if (option is not ("-redirectstandardoutput" or "-redirectstandarderror" or "-redirectstandardinput" or "-filepath")) continue;
            var path = variables.Expand(operands[index + 1], c.Directory);
            var action = option is "-redirectstandardoutput" or "-redirectstandarderror" ? result.Write(FileAction.WriteFull) : null;
            evidence.Record(path, action, c.Directory);
        }
    }
}
