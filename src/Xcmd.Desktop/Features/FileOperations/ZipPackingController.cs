// @implements create-archive
using Xcmd.Core.Browsing;
using Xcmd.Core.Transfers;
using Xcmd.Desktop.Features.FileOperations.Dialogs;
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Desktop.Features.FileOperations;

internal sealed class ZipPackingController(OperationDialogHost host, IFileOperationStore store, FileOperationQueue operations,
    Action<Func<Task>> execute, Func<bool> hasOpenDialog)
{
    private sealed record Draft(PanelView Panel, FileEntry[] Sources, string Directory, ZipNameDialog Dialog);

    private sealed class Submission(ZipPackingController controller, Draft draft)
    {
        private bool submitting;

        public void Show()
        {
            draft.Dialog.Submitted += text => controller.Schedule(() => SubmitAsync(text));
            draft.Dialog.Closed += (_, _) => controller.Close(draft.Panel);
            controller.Show(draft.Dialog);
        }

        private async Task SubmitAsync(string text)
        {
            if (submitting)
                return;
            submitting = true;
            try
            {
                await controller.SubmitAsync(draft, text);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
            {
                draft.Dialog.Error.Text = failure.Message;
            }
            finally { submitting = false; }
        }
    }

    public void Open(PanelView panel, FileEntry[] sources)
    {
        if (hasOpenDialog() || sources.Length == 0)
            return;
        var directory = Path.GetDirectoryName(sources[0].FullPath)!;
        var stem = sources.Length == 1 ? sources[0].IsDirectory || sources[0].Name.LastIndexOf('.') <= 0
            ? sources[0].Name : Path.GetFileNameWithoutExtension(sources[0].Name) : Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
        var dialog = new ZipNameDialog(directory, sources.Length, (string.IsNullOrEmpty(stem) ? "Archive" : stem) + ".zip", host.Feedback)
        {
            Background = host.Window.Background
        }.WithFeedbackId("ZipPackingController.dialog");
        host.Track(dialog);
        new Submission(this, new(panel, sources, directory, dialog)).Show();
    }

    private void Schedule(Func<Task> action) => execute(action);

    private void Show(ZipNameDialog dialog) => _ = dialog.ShowDialog(host.Window);

    private void Close(PanelView panel)
    {
        host.Track(null);
        host.RecordActivity();
        panel.FocusCurrent(scrollIntoView: false);
    }

    private async Task SubmitAsync(Draft draft, string text)
    {
        if (PanelRules.ValidateName(text) is { } error)
            throw new ArgumentException(error);
        var name = text.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? text : text + ".zip";
        var request = new FileOperationRequest(FileOperationKind.CreateZip, draft.Sources, draft.Directory, name);
        FileOperationRules.ValidateRequest(request);
        if (await store.InspectAsync(Path.Combine(draft.Directory, name), CancellationToken.None) != null)
            throw new IOException("An item with this name already exists. Choose another ZIP name.");
        if (!draft.Dialog.IsVisible)
            return;
        draft.Dialog.Close();
        operations.Enqueue(request);
    }
}
