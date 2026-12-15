// @implements see-repository-state
using Avalonia.Controls;
using Xcmd.Core.Commands;
using Xcmd.Desktop.Features.FileOperations.Dialogs;
using Xcmd.Desktop.Features.Git;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Infrastructure.Git;

namespace Xcmd.Desktop.Workspace.Git;

internal sealed class WorkspaceGitActionOptions
{
    internal required Window Owner
    {
        get; init;
    }
    internal required PanelView Left
    {
        get; init;
    }
    internal required PanelView Right
    {
        get; init;
    }
    internal required Func<PanelView> ActivePanel
    {
        get; init;
    }
    internal required Action<PanelView> Activate
    {
        get; init;
    }
    internal required Func<bool> HasOpenDialog
    {
        get; init;
    }
    internal required UiActions Ui
    {
        get; init;
    }
    internal required Action<Func<Task>> Execute
    {
        get; init;
    }
    internal required Action<string?> SetError
    {
        get; init;
    }
    internal required Action<string> SetStatus
    {
        get; init;
    }
    internal required Action RecordActivity
    {
        get; init;
    }
    internal required OperationDialogHost Dialogs
    {
        get; init;
    }
    internal required Action OpenHistory
    {
        get; init;
    }
    internal required Action RestoreFocus
    {
        get; init;
    }
    internal required Func<ExternalLaunch, Task> Launch
    {
        get; init;
    }
    internal string? Claude
    {
        get; init;
    }
}

internal sealed class WorkspaceGitActions(WorkspaceGitActionOptions options)
{
    private bool switching;

    internal static void Attach(WorkspaceGitActionOptions options)
    {
        var actions = new WorkspaceGitActions(options);
        PanelView[] panels = [options.Left, options.Right];
        new GitCommitController(options.Ui, options.Launch, options.Claude).Attach(panels, options.Activate, options.RestoreFocus, options.OpenHistory);
        foreach (var panel in panels)
        {
            panel.Git.BranchesRequested += root => options.Execute(() => actions.OpenBranchesAsync(panel, root));
            panel.Git.SwitchBranchRequested += (root, name) => options.Execute(() => actions.SwitchAsync(panel, root, name));
        }
    }

    private async Task OpenBranchesAsync(PanelView panel, string root, string? selectedBranch = null, string? error = null)
    {
        var branches = await GitBranches.LocalAsync(root);
        if (!options.Owner.IsVisible || options.HasOpenDialog() || options.ActivePanel() != panel || panel.Git.Status?.Root != root)
            return;
        var dialog = new GitBranchDialog(panel.Git.Status, branches, selectedBranch) { Background = options.Owner.Background }.WithFeedbackId("CommanderWindow.branches");
        if (error != null)
            dialog.ShowError(error);
        options.Dialogs.Track(dialog);
        dialog.Closed += (_, _) => { options.Dialogs.Track(null); options.RecordActivity(); options.ActivePanel().FocusCurrent(scrollIntoView: false); };
        dialog.SwitchRequested += name => options.Execute(() => SwitchAsync(panel, root, name, dialog));
        _ = dialog.ShowDialog(options.Owner);
    }

    private async Task SwitchAsync(PanelView panel, string root, string name, GitBranchDialog? dialog = null)
    {
        if (switching)
            return;
        switching = true;
        dialog?.SetSwitching(true);
        options.SetStatus("Switching to " + name + "…");
        try
        {
            if (!await TrySwitchAsync(panel, root, name, dialog))
                return;
        }
        finally { switching = false; dialog?.SetSwitching(false); }

        dialog?.Close();
        options.SetStatus("Switched to " + name + ".");
        await RefreshPanelsAsync(root);
    }

    private async Task<bool> TrySwitchAsync(PanelView panel, string root, string name, GitBranchDialog? dialog)
    {
        try
        {
            await GitBranches.SwitchAsync(root, name);
            return true;
        }
        catch (IOException failure)
        {
            options.SetError(failure.Message);
            if (dialog != null)
                dialog.ShowError(failure.Message);
            else
                await OpenBranchesAsync(panel, root, name, failure.Message);
            return false;
        }
    }

    private async Task RefreshPanelsAsync(string root)
    {
        foreach (var item in new[] { options.Left, options.Right })
        {
            if (!string.Equals(item.Git.Status?.Root, root, StringComparison.OrdinalIgnoreCase))
                continue;
            await item.RefreshAsync(() => item.EditingRow == null, () => options.ActivePanel() == item);
            await item.Git.PendingWork;
            item.Git.Refresh();
            await item.Git.PendingWork;
        }
    }
}
