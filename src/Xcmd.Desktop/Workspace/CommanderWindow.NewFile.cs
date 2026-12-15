// @implements create-file, create-folder
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.FileOperations.Dialogs;
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    public NameDialog? ActiveDialog
    {
        get; private set;
    }

    private void OpenCreateDirectoryDialog()
    {
        var panel = ActivePanel;
        if (!CanCreateDirectory(panel))
            return;
        var dialog = new NameDialog(Feedback) { Background = Background }.WithFeedbackId("CommanderWindow.dialog");
        Feedback.Attach(dialog);
        ActiveDialog = dialog;
        dialog.Submitted += name => Execute(() => CreateDirectoryAsync(panel, dialog, name));
        dialog.Closed += (_, _) => { ActiveDialog = null; RecordActivity(); panel.FocusCurrent(); };
        _ = dialog.ShowDialog(this);
        dialog.Editor.Focus();
    }

    private bool CanCreateDirectory(PanelView panel)
    {
        if (panel.IsSearchResults)
        {
            SetError("Open a folder before creating a directory (Escape leaves search results).");
            return false;
        }
        if (!ArchivePath.IsEntry(panel.Session.DirectoryPath))
            return true;
        SetError(ArchivePath.ReadOnlyMessage(panel.Session.DirectoryPath, "Archives are read-only. Choose a regular folder."));
        return false;
    }

    private async Task CreateDirectoryAsync(PanelView panel, NameDialog dialog, string name)
    {
        var error = PanelRules.ValidateName(name);
        if (error != null)
        {
            dialog.Error.Text = error;
            return;
        }
        try
        {
            await panel.Session.FileSystem.CreateDirectoryAsync(panel.Session.DirectoryPath, name);
            dialog.Close();
            await panel.LoadAsync(panel.Session.DirectoryPath, selectName: name);
            panel.FocusCurrent();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            dialog.Error.Text = failure.Message;
        }
    }

    private void OpenCreateFileDialog()
    {
        if (HasOpenDialog)
            return;
        var panel = ActivePanel;
        var directory = panel.Session.DirectoryPath;
        if (panel.IsSearchResults || ArchivePath.IsEntry(directory))
        {
            SetError("Open a regular destination folder before creating a file.");
            return;
        }
        ResetQuickJump();
        var dialog = new NameDialog(Feedback, file: true) { Background = Background }.WithFeedbackId("CommanderWindow.NewFile.dialog");
        Feedback.Attach(dialog);
        ActiveDialog = dialog;
        var context = new NewFileContext(panel, dialog, directory);
        dialog.Submitted += name => Execute(() => SubmitNewFileAsync(context, name));
        dialog.Closed += (_, _) => { ActiveDialog = null; RecordActivity(); panel.FocusCurrent(); };
        _ = dialog.ShowDialog(this);
        dialog.Editor.Focus();
    }

    private async Task SubmitNewFileAsync(NewFileContext context, string name)
    {
        if (context.Submitting)
            return;
        if (PanelRules.ValidateName(name) is { } error)
        {
            context.Dialog.Error.Text = error;
            return;
        }
        context.Submitting = true;
        try
        {
            var launch = await viewing.CreateFileAsync(Path.Combine(context.Directory, name), context.Directory);
            context.Dialog.Close();
            if (context.Panel.Session.DirectoryPath == context.Directory)
                await context.Panel.LoadAsync(context.Directory, selectName: name);
            await LaunchExternalAsync(launch);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (context.Dialog.IsVisible)
                context.Dialog.Error.Text = failure.Message;
            else
                SetError(failure.Message);
        }
        finally { context.Submitting = false; }
    }

    private sealed class NewFileContext(PanelView panel, NameDialog dialog, string directory)
    {
        internal PanelView Panel { get; } = panel;
        internal NameDialog Dialog { get; } = dialog;
        internal string Directory { get; } = directory;
        internal bool Submitting
        {
            get; set;
        }
    }
}
