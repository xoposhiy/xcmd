// @implements agent-session-file-actions
namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal sealed class ShellFileActions
{
    private readonly ShellInput input;
    private readonly FileActionEvidence evidence;
    private readonly List<ShellCommand> commands;
    private readonly ShellResult result;

    internal ShellFileActions(ShellInput input, ToolResult? toolResult, FileActionEvidence evidence)
    {
        this.input = input;
        this.evidence = evidence;
        commands = ShellSyntax.Parse(input.Command, evidence.Directory ?? "", evidence.Paths);
        result = new(toolResult, commands);
    }

    internal void Observe()
    {
        ObserveCommands();
        EmbeddedScripts.ObserveCommands(commands, result, evidence);
        EmbeddedScripts.ObserveLoops(input, result, evidence);
        ShellLoopReads.Observe(input, result, evidence);
        if (!result.DiagnosticOnly)
            new ShellOutput(evidence.Paths, commands, result).Observe(evidence);
    }

    private void ObserveCommands()
    {
        var variableReads = new PowerShellVariableReads(commands, result, evidence);
        foreach (var command in commands)
        {
            PowerShellProcesses.Observe(command, variableReads.Variables, result, evidence);
            variableReads.Observe(command);
            new CommandOperands(commands, command, result, evidence).Observe(variableReads.Variables);
        }
        if (input.Shell is null or ShellKind.PowerShell)
            PowerShellScriptScan.Observe(input, result, evidence);
    }
}
