// @implements transfer-entries, duplicate-entry
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Xcmd.Core.Browsing;
using Xcmd.Core.Transfers;

namespace Xcmd.Desktop.Features.FileOperations.Dialogs;

public sealed class FileTransferDialog : Window
{
    public TextBox Destination { get; } = new TextBox() { Name = "TransferDestination" }.WithFeedbackId("FileTransferDialog.Destination");
    public TextBlock Error { get; } = UiLayout.Error();
    public bool IsSubmitting
    {
        get; set;
    }
    public event Action<string>? Submitted;

    public FileTransferDialog(FileTransferDraft draft, Feedback.FeedbackController feedback)
    {
        var destination = draft.InitialDestination;
        var title = draft.Kind == FileOperationKind.Copy ? "Copy" : "Move";
        UiLayout.FixedDialog(this, title, 620);
        Destination.Text = destination;
        AutomationProperties.SetAutomationId(Destination, "file-transfer.destination");
        var confirmKey = draft.Kind == FileOperationKind.Copy ? OperationShortcuts.Copy : OperationShortcuts.Move;
        var confirm = new Button { Content = new AccessText { Text = confirmKey.AccessLabel(title), ShowAccessKey = true }.WithFeedbackId("FileTransferDialog.confirmLabel"), Name = "ConfirmFileTransfer", IsDefault = true }.WithFeedbackId("FileTransferDialog.confirm");
        var cancel = new Button { Content = new AccessText { Text = OperationShortcuts.Cancel.AccessLabel("Cancel"), ShowAccessKey = true }.WithFeedbackId("FileTransferDialog.cancelLabel"), Name = "CancelFileTransfer", Margin = new Thickness(8, 0, 0, 0) }.WithFeedbackId("FileTransferDialog.cancel");
        confirm.Click += (_, _) => Submit();
        cancel.Click += (_, _) => Close();
        DialogActions.FollowFocus(this, confirm, cancel);
        Content = new StackPanel
        {
            Margin = UiPalette.FormMargin,
            Spacing = 8,
            Children =
            {
                SourceLabel(draft.Sources), Destination, Error,
                UiLayout.Actions(confirm, cancel)
            }
        }.WithFeedbackId("FileTransferDialog.content");
        Opened += (_, _) => FocusDestination(destination);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (!feedback.IsPickingIn(this) && HandleKey(e, confirmKey))
                e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    private TextBlock SourceLabel(FileEntry[] sources)
    {
        var source = new TextBlock
        {
            Text = $"{Title} {(sources.Length == 1 ? sources[0].Name : $"{sources.Length} items")} to:",
            TextTrimming = TextTrimming.CharacterEllipsis
        }.WithFeedbackId("FileTransferDialog.source");
        ToolTip.SetTip(source, string.Join("\n", sources.Select(entry => entry.FullPath)));
        return source;
    }

    /// <summary>Selects the whole folder path, or only the file name when the destination names a file.</summary>
    private void FocusDestination(string destination)
    {
        Destination.Focus();
        if (Path.EndsInDirectorySeparator(destination))
            Destination.SelectAll();
        else
        {
            Destination.SelectionStart = destination.Length - Path.GetFileName(destination).Length;
            Destination.SelectionEnd = destination.Length;
        }
    }

    private bool HandleKey(KeyEventArgs e, Shortcut confirmKey)
    {
        if (OperationShortcuts.Cancel.Matches(e))
            Close();
        else if (confirmKey.Matches(e) || e.Key == Key.Enter && Destination.IsKeyboardFocusWithin)
            Submit();
        else
            return false;
        return true;
    }

    private void Submit()
    {
        if (!IsSubmitting)
            Submitted?.Invoke(Destination.Text ?? "");
    }
}

/// <summary>A copy or move that waits for the user to confirm the destination.</summary>
/// <param name="SamePanel">The destination is the source directory, so a single entry gets a copy name.</param>
public sealed record FileTransferDraft(FileOperationKind Kind, FileEntry[] Sources, string SourceDirectory, string TargetDirectory, bool SamePanel)
{
    public string InitialDestination => SamePanel && Sources.Length == 1
        ? Path.Combine(TargetDirectory, FileOperationNames.CopyName(Sources[0]))
        : Path.TrimEndingDirectorySeparator(TargetDirectory) + Path.DirectorySeparatorChar;
}
