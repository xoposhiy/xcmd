// @implements see-repository-state
using Xcmd.Core.Commands;
using Xcmd.Desktop.Features.FileOperations.Dialogs;
using Xcmd.Desktop.Features.Git;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Infrastructure.Git;

namespace Xcmd.Desktop.Workspace;

internal sealed class WorkspaceGitActions(WorkspaceHost host, OperationDialogHost dialogs)
{
    private bool switching;

    public static void Attach(WorkspaceHost host, OperationDialogHost dialogs, Action openHistory, Action restoreFocus,
        Func<ExternalLaunch, Task> launch, string? claude)
    {
        var actions = new WorkspaceGitActions(host, dialogs);
        PanelView[] panels = [host.Panels.Left, host.Panels.Right];
        new GitCommitController(host.Ui, launch, claude).Attach(panels, host.Panels.Activate, restoreFocus, openHistory);
        foreach (var panel in panels)
        {
            panel.Git.BranchesRequested += root => host.Ui.Execute(() => actions.OpenBranchesAsync(panel, root));
            panel.Git.SwitchBranchRequested += (root, name) => host.Ui.Execute(() => actions.SwitchAsync(panel, root, name));
        }
    }

    private async Task OpenBranchesAsync(PanelView panel, string root, string? selectedBranch = null, string? error = null)
    {
        var branches = await GitBranches.LocalAsync(root);
        if (!host.Owner.IsVisible || host.HasOpenDialog() || host.Panels.Active != panel || panel.Git.Status?.Root != root)
            return;
        var dialog = new GitBranchDialog(panel.Git.Status, branches, selectedBranch) { Background = host.Owner.Background }.WithFeedbackId("CommanderWindow.branches");
        if (error != null)
            dialog.ShowError(error);
        dialogs.Track(dialog);
        dialog.Closed += (_, _) => { dialogs.Track(null); host.RecordActivity(); host.Panels.Active.FocusCurrent(scrollIntoView: false); };
        dialog.SwitchRequested += name => host.Ui.Execute(() => SwitchAsync(panel, root, name, dialog));
        _ = dialog.ShowDialog(host.Owner);
    }

    private async Task SwitchAsync(PanelView panel, string root, string name, GitBranchDialog? dialog = null)
    {
        if (switching)
            return;
        switching = true;
        dialog?.SetSwitching(true);
        host.Ui.SetStatus("Switching to " + name + "…");
        try
        {
            await GitBranches.SwitchAsync(root, name);
        }
        catch (IOException failure)
        {
            host.Ui.SetError(failure.Message);
            if (dialog != null)
                dialog.ShowError(failure.Message);
            else
                await OpenBranchesAsync(panel, root, name, failure.Message);
            return;
        }
        finally { switching = false; dialog?.SetSwitching(false); }

        dialog?.Close();
        host.Ui.SetStatus("Switched to " + name + ".");
        foreach (var item in new[] { host.Panels.Left, host.Panels.Right })
        {
            if (!string.Equals(item.Git.Status?.Root, root, StringComparison.OrdinalIgnoreCase))
                continue;
            await item.RefreshAsync(() => item.EditingRow == null, () => host.Panels.Active == item);
            await item.Git.PendingWork;
            item.Git.Refresh();
            await item.Git.PendingWork;
        }
    }
}
