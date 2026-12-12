// @implements agent-session-file-actions
namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal sealed class ShellFileActions
{
    private readonly ShellInput input;
    internal List<ShellCommand> Commands { get; }
    internal ShellResult Result { get; }

    internal ShellFileActions(ShellInput input, ToolResult? result, RecordedPaths paths, string directory)
    {
        this.input = input;
        Commands = ShellSyntax.Parse(input.Command, directory, paths);
        Result = new(result, Commands);
    }

    internal void Observe(FileActionEvidence evidence)
    {
        ObserveCommands(evidence);
        EmbeddedScripts.ObserveCommands(Commands, Result, evidence);
        EmbeddedScripts.ObserveLoops(input, Result, evidence);
        ShellLoopReads.Observe(input, Result, evidence);
        if (!Result.DiagnosticOnly)
            new ShellOutput(evidence.Paths, Commands, Result.Output).Observe(evidence);
    }

    private void ObserveCommands(FileActionEvidence evidence)
    {
        var variables = new PowerShellPaths();
        foreach (var command in Commands)
        {
            variables.Bind(command, Result, evidence);
            new CommandOperands(command, Result, evidence).Observe(variables);
        }
        if (input.Shell is null or ShellKind.PowerShell)
            variables.ScanScript(input, Result, evidence);
    }
}
