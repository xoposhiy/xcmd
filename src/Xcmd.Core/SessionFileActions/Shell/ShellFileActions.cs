// @implements agent-session-file-actions
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Commands;
using Xcmd.Core.SessionFileActions.Shell.Output;
using Xcmd.Core.SessionFileActions.Shell.Parsing;
using Xcmd.Core.SessionFileActions.Shell.Scripts;
using Xcmd.Core.SessionFileActions.Shell.Scripts.PowerShell;

namespace Xcmd.Core.SessionFileActions.Shell;

// Bash, PowerShell and cmd.exe calls: command arguments, inline scripts, loops and output lines.
internal static class ShellFileActions
{
    public static List<RecognizedFile> Recognize(ToolCall call, RecordedPaths paths)
    {
        if (call.Input is not ShellInput input)
            return [];
        var commands = ShellSyntax.Parse(input.Command, paths.WorkingDirectory, paths);
        var result = new ShellResult(call.Result, commands);
        var files = RecognizeCommands(input, commands, result, paths);
        files.AddRange(EmbeddedScripts.RecognizeCommands(commands, result, paths));
        files.AddRange(EmbeddedScripts.RecognizeLoops(input, result, paths));
        files.AddRange(ShellExcerptLoopReads.Recognize(input, result, paths));
        if (input.Shell is null or ShellKind.Bash)
            files.AddRange(ShellNumberedLoopReads.Recognize(commands, result, paths));
        if (!result.DiagnosticOnly)
            files.AddRange(new ShellOutput(paths, commands, result).Recognize());
        return files;
    }

    private static List<RecognizedFile> RecognizeCommands(ShellInput input, List<ShellCommand> commands, ShellResult result,
        RecordedPaths paths)
    {
        var files = new List<RecognizedFile>();
        var variableReads = new PowerShellVariableReads(commands, result, paths);
        foreach (var command in commands)
        {
            files.AddRange(StartProcessCommand.Recognize(command, variableReads.Variables, result, paths));
            files.AddRange(variableReads.Recognize(command));
            files.AddRange(new CommandFileActions(commands, command, result, paths).Recognize(variableReads.Variables));
        }
        if (input.Shell is null or ShellKind.PowerShell)
            files.AddRange(PowerShellScriptScan.Recognize(input, result, paths));
        return files;
    }
}
