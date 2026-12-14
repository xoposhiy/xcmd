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

    public FileTransferDialog(FileOperationKind kind, FileEntry[] sources, string directory, Feedback.FeedbackController feedback, bool copyHere = false)
    {
        var destination = copyHere && sources.Length == 1 ? Path.Combine(directory, FileOperationNames.CopyName(sources[0]))
            : Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar;
        Title = kind == FileOperationKind.Copy ? "Copy" : "Move";
        Width = 620;
        MinWidth = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Destination.Text = destination;
        AutomationProperties.SetAutomationId(Destination, "file-transfer.destination");
        var source = new TextBlock
        {
            Text = $"{Title} {(sources.Length == 1 ? sources[0].Name : $"{sources.Length} items")} to:",
            TextTrimming = TextTrimming.CharacterEllipsis
        }.WithFeedbackId("FileTransferDialog.source");
        ToolTip.SetTip(source, string.Join("\n", sources.Select(entry => entry.FullPath)));
        var confirmKey = kind == FileOperationKind.Copy ? OperationShortcuts.Copy : OperationShortcuts.Move;
        var confirm = new Button { Content = new AccessText { Text = confirmKey.AccessLabel(Title), ShowAccessKey = true }.WithFeedbackId("FileTransferDialog.confirmLabel"), Name = "ConfirmFileTransfer", IsDefault = true }.WithFeedbackId("FileTransferDialog.confirm");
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
                source, Destination, Error,
                UiLayout.Actions(confirm, cancel)
            }
        }.WithFeedbackId("FileTransferDialog.content");
        Opened += (_, _) =>
        {
            Destination.Focus();
            if (Path.EndsInDirectorySeparator(destination))
                Destination.SelectAll();
            else
            {
                Destination.SelectionStart = destination.Length - Path.GetFileName(destination).Length;
                Destination.SelectionEnd = destination.Length;
            }
        };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (feedback.IsPickingIn(this) || feedback.ActiveComment != null)
                return;
            if (OperationShortcuts.Cancel.Matches(e))
            {
                Close();
                e.Handled = true;
            }
            else if (confirmKey.Matches(e))
            {
                Submit();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && Destination.IsKeyboardFocusWithin)
            {
                Submit();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
    }

    private void Submit()
    {
        if (!IsSubmitting)
            Submitted?.Invoke(Destination.Text ?? "");
    }
}
