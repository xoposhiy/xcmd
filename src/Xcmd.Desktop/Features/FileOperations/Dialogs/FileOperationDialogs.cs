// @implements delete-entries, resolve-conflicts
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Core.Browsing;
using Xcmd.Core.Transfers;

namespace Xcmd.Desktop.Features.FileOperations.Dialogs;

public sealed class FileConflictDialog : Window
{
    public CheckBox ApplyToAll { get; } = new CheckBox() { Content = new AccessText { Text = OperationShortcuts.Apply.AccessLabel("Apply to all"), ShowAccessKey = true }.WithFeedbackId("FileOperationDialogs.applyLabel"), Name = "ConflictApplyToAll" }.WithFeedbackId("FileOperationDialogs.ApplyToAll");
    public TextBox NewName { get; } = new TextBox() { Name = "ConflictNewName" }.WithFeedbackId("FileOperationDialogs.NewName");
    public TextBlock Error { get; } = UiLayout.Error();
    public event Action<ConflictDecision>? Decided;

    public FileConflictDialog(FileConflict conflict, Feedback.FeedbackController feedback)
    {
        UiLayout.FixedDialog(this, "Name conflict", 620);
        var replaceAllowed = !conflict.Source.IsDirectory && !conflict.Destination.IsDirectory && !conflict.Destination.IsLink;
        NewName.Text = FileOperationNames.CopyName(conflict.Source);
        AutomationProperties.SetAutomationId(NewName, "file-conflict.new-name");
        ToolTip.SetTip(ApplyToAll, "Apply Skip or Replace to matching conflicts in this operation.");
        var skip = Choice(OperationShortcuts.Skip.AccessLabel("Skip"), "ConflictSkip", ConflictAction.Skip);
        var replace = Choice(OperationShortcuts.Replace.AccessLabel("Replace"), "ConflictReplace", ConflictAction.Replace);
        replace.IsEnabled = replaceAllowed;
        var rename = Choice(OperationShortcuts.Rename.AccessLabel("Rename"), "ConflictRename", ConflictAction.Rename);
        var cancel = Choice(OperationShortcuts.Cancel.AccessLabel("Cancel operation"), "ConflictCancel", ConflictAction.Cancel);
        ApplyToAll.IsCheckedChanged += (_, _) => ShowApplyToAll(skip, replace);
        Content = new StackPanel
        {
            Margin = UiPalette.FormMargin,
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = conflict.Source.Name + " already exists", FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }.WithFeedbackId("FileOperationDialogs.content.2"),
                BuildComparison(conflict), ApplyToAll, BuildNameRow(), Error,
                UiLayout.Actions(skip, rename, replace, cancel)
            }
        }.WithFeedbackId("FileOperationDialogs.content.3");
        FollowDefaultChoice([skip, rename, replace, cancel], skip, rename);
        Opened += (_, _) => skip.Focus();
        AddHandler(KeyDownEvent, (_, e) => HandleKey(e, feedback, replaceAllowed), RoutingStrategies.Tunnel);
    }

    private void ShowApplyToAll(Button skip, Button replace)
    {
        var all = ApplyToAll.IsChecked == true;
        ((AccessText)skip.Content!).Text = OperationShortcuts.Skip.AccessLabel(all ? "Skip all" : "Skip");
        ((AccessText)replace.Content!).Text = OperationShortcuts.Replace.AccessLabel(all ? "Replace all" : "Replace");
    }

    private static Grid BuildComparison(FileConflict conflict)
    {
        var comparison = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") }.WithFeedbackId("FileOperationDialogs.comparison");
        comparison.Children.Add(Describe("Source", conflict.Source));
        var target = Describe("Destination", conflict.Destination);
        target.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(target, 1);
        comparison.Children.Add(target);
        return comparison;
    }

    private Grid BuildNameRow()
    {
        var nameRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") }.WithFeedbackId("FileOperationDialogs.nameRow");
        nameRow.Children.Add(new TextBlock { Text = "New name", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center }.WithFeedbackId("FileOperationDialogs.content"));
        Grid.SetColumn(NewName, 1);
        nameRow.Children.Add(NewName);
        return nameRow;
    }

    private Button Choice(string label, string name, ConflictAction action)
    {
        var button = new Button { Content = new AccessText { Text = label, ShowAccessKey = true }.WithFeedbackId("FileOperationDialogs.choiceLabel"), Name = name, Margin = new Thickness(0, 0, 8, 4) }.WithFeedbackId("FileOperationDialogs.button");
        AutomationProperties.SetAutomationId(button, "file-conflict." + action.ToString().ToLowerInvariant());
        button.Click += (_, _) => Decide(action);
        return button;
    }

    /// <summary>Makes the focused choice the default; the name editor makes Rename the default.</summary>
    private void FollowDefaultChoice(Button[] choices, Button initial, Button rename)
    {
        void Default(Button selected)
        {
            foreach (var button in choices)
                button.IsDefault = button == selected;
        }
        Default(initial);
        NewName.GotFocus += (_, _) => Default(rename);
        foreach (var button in choices)
            button.GotFocus += (_, _) => Default(button);
    }

    private void HandleKey(KeyEventArgs e, Feedback.FeedbackController feedback, bool replaceAllowed)
    {
        if (feedback.IsPickingIn(this))
            return;
        if (OperationShortcuts.Cancel.Matches(e))
        {
            Decided?.Invoke(new(ConflictAction.Cancel));
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && NewName.IsFocused)
        {
            Decide(ConflictAction.Rename);
            e.Handled = true;
        }
        else
            e.Handled = HandleAccessKey(e, replaceAllowed);
    }

    private bool HandleAccessKey(KeyEventArgs e, bool replaceAllowed)
    {
        if (OperationShortcuts.Apply.Matches(e))
        {
            ApplyToAll.IsChecked = ApplyToAll.IsChecked != true;
            ApplyToAll.Focus();
            return true;
        }
        ConflictAction? action = e switch
        {
            _ when replaceAllowed && OperationShortcuts.Replace.Matches(e) => ConflictAction.Replace,
            _ when OperationShortcuts.Skip.Matches(e) => ConflictAction.Skip,
            _ when OperationShortcuts.Rename.Matches(e) => ConflictAction.Rename,
            _ => null
        };
        if (action is not { } choice)
            return false;
        Decide(choice);
        return true;
    }

    private static StackPanel Describe(string label, FileEntry entry)
    {
        var path = new TextBlock { Text = Path.GetDirectoryName(entry.FullPath), TextTrimming = TextTrimming.LeadingCharacterEllipsis }.WithFeedbackId("FileOperationDialogs.path");
        ToolTip.SetTip(path, entry.FullPath);
        return new StackPanel
        {
            Spacing = 3,
            Children =
            {
                new TextBlock { Text = label, Foreground = UiPalette.Secondary }.WithFeedbackId("FileOperationDialogs.Describe"), path,
                new TextBlock { Text = entry.IsDirectory ? "Folder" : $"{entry.Size:N0} bytes" }.WithFeedbackId("FileOperationDialogs.Describe.2"),
                new TextBlock { Text = $"{entry.ModifiedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}" }.WithFeedbackId("FileOperationDialogs.Describe.3")
            }
        }.WithFeedbackId("FileOperationDialogs.Describe.4");
    }

    private void Decide(ConflictAction action)
    {
        if (action == ConflictAction.Rename && PanelRules.ValidateName(NewName.Text ?? "") is { } error)
        {
            Error.Text = error;
            NewName.Focus();
            return;
        }
        Decided?.Invoke(new(action, NewName.Text, action != ConflictAction.Rename && ApplyToAll.IsChecked == true));
    }
}

public sealed class FileDeleteDialog : Window
{
    public RadioButton Recycle { get; } = new RadioButton() { Content = new AccessText { Text = OperationShortcuts.Recycle.AccessLabel("Recycle Bin"), ShowAccessKey = true }.WithFeedbackId("FileOperationDialogs.Recycle"), Name = "DeleteToRecycleBin", GroupName = "DeleteMode" }.WithFeedbackId("FileOperationDialogs.Recycle.2");
    public RadioButton Permanently { get; } = new RadioButton() { Content = new AccessText { Text = OperationShortcuts.Permanent.AccessLabel("Permanently"), ShowAccessKey = true }.WithFeedbackId("FileOperationDialogs.Permanently"), Name = "DeletePermanently", GroupName = "DeleteMode", Margin = new Thickness(16, 0, 0, 0) }.WithFeedbackId("FileOperationDialogs.Permanently.2");
    private readonly TextBlock question = new TextBlock() { FontWeight = FontWeight.SemiBold }.WithFeedbackId("FileOperationDialogs.question");
    public FileOperationKind SelectedKind => Permanently.IsChecked == true ? FileOperationKind.Delete : FileOperationKind.Recycle;
    public event Action<FileOperationKind>? Confirmed;

    public FileDeleteDialog(FileOperationRequest request, Feedback.FeedbackController feedback)
    {
        UiLayout.FixedDialog(this, "Delete", 460);
        Permanently.IsChecked = request.Kind == FileOperationKind.Delete;
        Recycle.IsChecked = !Permanently.IsChecked;
        UpdateQuestion();
        foreach (var option in new[] { Recycle, Permanently })
            option.PropertyChanged += (_, e) => { if (e.Property == RadioButton.IsCheckedProperty) UpdateQuestion(); };
        var confirm = ConfirmButton();
        var cancel = new Button { Content = new AccessText { Text = OperationShortcuts.Cancel.AccessLabel("Cancel"), ShowAccessKey = true }.WithFeedbackId("FileOperationDialogs.cancelLabel"), Name = "CancelFileDelete" }.WithFeedbackId("FileOperationDialogs.cancel");
        DialogActions.FollowFocus(this, confirm, cancel);
        AutomationProperties.SetAutomationId(confirm, "file-delete.confirm");
        confirm.Click += (_, _) => Confirmed?.Invoke(SelectedKind);
        cancel.Click += (_, _) => Close();
        Content = BuildContent(request.Sources, confirm, cancel);
        Opened += (_, _) => confirm.Focus();
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (!feedback.IsPickingIn(this) && HandleKey(e))
                e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    private static Button ConfirmButton() => new Button
    {
        Content = new AccessText { Text = OperationShortcuts.ConfirmDelete.AccessLabel("Yes"), ShowAccessKey = true }.WithFeedbackId("FileOperationDialogs.confirmLabel"),
        Name = "ConfirmFileDelete",
        IsDefault = true,
        Margin = new Thickness(0, 0, 8, 0)
    }.WithFeedbackId("FileOperationDialogs.confirm");

    private StackPanel BuildContent(FileEntry[] sources, Button confirm, Button cancel) => new StackPanel
    {
        Margin = UiPalette.FormMargin,
        Spacing = 10,
        Children =
        {
            question, SelectionLabel(sources),
            new StackPanel { Orientation = Orientation.Horizontal, Children = { Recycle, Permanently } }.WithFeedbackId("FileOperationDialogs.content.4"),
            UiLayout.Actions(confirm, cancel)
        }
    }.WithFeedbackId("FileOperationDialogs.content.5");

    private static TextBlock SelectionLabel(FileEntry[] sources)
    {
        var selection = new TextBlock { Text = sources.Length == 1 ? sources[0].Name : $"{sources.Length} items", TextTrimming = TextTrimming.CharacterEllipsis }.WithFeedbackId("FileOperationDialogs.selection");
        ToolTip.SetTip(selection, string.Join("\n", sources.Select(entry => entry.FullPath)));
        return selection;
    }

    private bool HandleKey(KeyEventArgs e)
    {
        if (OperationShortcuts.Recycle.Matches(e) || OperationShortcuts.Permanent.Matches(e))
        {
            var option = OperationShortcuts.Recycle.Matches(e) ? Recycle : Permanently;
            option.IsChecked = true;
            option.Focus();
        }
        else if (OperationShortcuts.ConfirmDelete.Matches(e) || e.Key == Key.Enter && FocusManager?.GetFocusedElement() is RadioButton)
            Confirmed?.Invoke(SelectedKind);
        else if (OperationShortcuts.Cancel.Matches(e))
            Close();
        else
            return false;
        return true;
    }

    private void UpdateQuestion() => question.Text = SelectedKind == FileOperationKind.Delete ? "Delete permanently?" : "Move to Recycle Bin?";
}
