// @implements browse-history, delegate-commit, sync-repository, inspect-ci-status
using Xcmd.Core.Commands;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Infrastructure.Git;

namespace Xcmd.Desktop.Features.Git;

internal sealed class GitCommitController(UiActions ui, Func<ExternalLaunch, Task> launch, string? executable)
{
    private readonly ClaudeCommitLauncher launcher = new(executable);
    private bool remoteCommandRunning;

    public void Attach(PanelView[] panels, Action<PanelView> activate, Action restoreFocus, Action openLog)
    {
        foreach (var panel in panels)
        {
            panel.Git.LogRequested += () => { activate(panel); openLog(); };
            panel.Git.Actions.Opened += (_, _) => activate(panel);
            panel.Git.Actions.Closed += (_, _) => restoreFocus();
            panel.Git.WorkflowRunRequested += request =>
            {
                restoreFocus();
                ui.Execute(() => launch(request));
            };
            panel.Git.CommitRequested += directory => ui.Execute(() => CommitAsync(directory));
            panel.Git.RemoteCommandRequested += (root, command) => ui.Execute(() => RunRemoteCommandAsync(panels, root, command));
        }
    }

    private async Task CommitAsync(string directory)
    {
        var request = await launcher.PrepareAsync(directory);
        await launch(request);
        ui.SetStatus("Opened Claude Code for commit: " + request.WorkingDirectory);
    }

    private async Task RunRemoteCommandAsync(PanelView[] panels, string root, GitRemoteCommand command)
    {
        if (remoteCommandRunning)
            return;
        remoteCommandRunning = true;
        var operation = command == GitRemoteCommand.Push ? "Git push" : "Git pull";
        ui.SetStatus(operation + " in progress…");
        try
        {
            await GitRemoteCommands.RunAsync(root, command);
            ui.SetStatus(operation + " completed.");
        }
        finally
        {
            remoteCommandRunning = false;
            foreach (var item in panels)
                item.Git.Refresh();
        }
    }
}
