// @implements agent-session-file-actions
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Commands;

// Start-Process names its executable and redirect files through options.
internal static class StartProcessCommand
{
    public static List<RecognizedFile> Recognize(ShellCommand c, PowerShellVariables variables, ShellResult result, RecordedPaths paths)
    {
        var files = new List<RecognizedFile>();
        var args = c.Is("Start-Process", "saps") ? c.Args :
            c.Name.StartsWith('$') && c.Args is ["=", var name, .. var rest] &&
                name.Equals("Start-Process", StringComparison.OrdinalIgnoreCase) ? rest : null;
        if (args == null)
            return files;
        var operands = PowerShellVariables.GroupPathExpressions(args).ToArray();
        for (var index = 0; index + 1 < operands.Length; index++)
        {
            var option = operands[index].ToLowerInvariant();
            if (option is not ("-redirectstandardoutput" or "-redirectstandarderror" or "-redirectstandardinput" or "-filepath"))
                continue;
            var path = variables.Expand(operands[index + 1], c.Directory);
            var action = option is "-redirectstandardoutput" or "-redirectstandarderror" ? result.ClassifyWrite(FileAction.WriteFull) : null;
            if (paths.ToRecognizedFile(path, action, c.Directory) is { } file)
                files.Add(file);
        }
        return files;
    }
}
