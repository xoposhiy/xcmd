// @implements open-viewers, quick-view-file, choose-view-mode, read-large-files, find-viewer-text, highlight-source, reader-themes, follow-log, open-viewed-file, read-working-file-diff, report-control, report-highlighting
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Xcmd.Desktop.Features.Viewer.Reading;


namespace Xcmd.Desktop.Features.Viewer;

public sealed partial class FileViewer
{
    private readonly List<MenuItem> textCommands = [];
    private MenuItem specializedModeItem = null!;
    private MenuItem editItem = null!;
    private MenuItem openItem = null!;

    private MenuItem MenuCommand(string title, string id, Action action, KeyGesture? gesture = null) =>
        ReaderShortcuts.MenuCommand(this, title, id, action, gesture);

    internal static partial class ReaderShortcuts
    {
        internal static MenuItem MenuCommand(FileViewer reader, string title, string id, Action action, KeyGesture? gesture = null)
        {
            var item = new MenuItem { Header = title, Name = id, InputGesture = gesture }.WithFeedbackId("FileViewerWindow.Menu.item");
            AutomationProperties.SetAutomationId(item, id);
            item.Click += (_, _) => action();
            if (id is "viewer.edit" or "viewer.open")
            {
                item.IsEnabled = !reader.IsDocumentReadOnly;
                ToolTip.SetTip(item, reader.IsDocumentReadOnly ? "This Git view is read-only." : null);
            }
            return item;
        }

        internal static void BuildMenu(FileViewer reader)
        {
            List<MenuItem> Items(string menu)
            {
                var items = new List<MenuItem>();
                foreach (var command in Shortcuts.Where(c => c.Menu == menu))
                {
                    if (command.Key == ReaderKeys.QuickViewFocus && !reader.IsEmbedded || reader.IsEmbedded && (command.Key == ReaderKeys.PreviousFileKey || command.Key == ReaderKeys.NextFileKey))
                        continue;
                    var item = MenuCommand(reader, command.Title, "viewer." + command.Id, () => command.Run(reader), command.Key.Gesture);
                    command.Attach?.Invoke(reader, item);
                    if (command.TextOnly)
                        reader.textCommands.Add(item);
                    items.Add(item);
                }
                return items;
            }
            var view = Items("View");
            view.Add(reader.BuildThemeMenu());
            view.Add(reader.BuildSyntaxMenu());
            var help = Items("Help");
            reader.ConfigureSyntaxReporting();
            foreach (var choice in EncodingChoice.All)
            {
                var item = MenuCommand(reader, choice.Label, "viewer.encoding." + choice.CodePage, () => reader.SelectEncoding(choice));
                item.ToggleType = MenuItemToggleType.Radio;
                item.GroupName = "encoding";
                reader.encodingItems[choice.CodePage] = item;
            }
            reader.Commands.ItemsSource = new MenuItem[]
            {
                new MenuItem { Header = "File", ItemsSource = Items("File") }.WithFeedbackId("FileViewerWindow.Menu.BuildMenu"),
                new MenuItem { Header = "View", ItemsSource = view }.WithFeedbackId("FileViewerWindow.Menu.BuildMenu.2"),
                new MenuItem { Header = "Encoding", ItemsSource = reader.encodingItems.Values }.WithFeedbackId("FileViewerWindow.Menu.BuildMenu.3"),
                new MenuItem { Header = "Search", ItemsSource = Items("Search") }.WithFeedbackId("FileViewerWindow.Menu.BuildMenu.4"),
                new MenuItem { Header = "Navigate", ItemsSource = Items("Navigate") }.WithFeedbackId("FileViewerWindow.Menu.BuildMenu.5"),
                new MenuItem { Header = "Help", IsVisible = !reader.feedback.Connected, ItemsSource = help }.WithFeedbackId("FileViewerWindow.Menu.BuildMenu.6")
            };
        }
    }

    private void UpdateExternalItems() => editItem.IsEnabled = openItem.IsEnabled = HasFile && !IsDocumentReadOnly;

    private void BeginFeedback()
    {
        if (TopLevel.GetTopLevel(this) is Window window)
            feedback.Begin(window);
    }

    private void ToggleWrapping()
    {
        if (structuredReader.IsActive)
            return;
        var anchor = FirstVisibleByte;
        var diffTop = DiffTop;
        wrapLines = !wrapLines;
        UpdateControls();
        TextContent.UpdateLayout();
        if (diff == null)
            RestoreTopByte(anchor);
        else
            PlaceDiff(diffTop);
        TextContent.Focus();
    }

    private void ToggleInformation()
    {
        information.IsVisible = !information.IsVisible;
        UpdateControls();
        TextContent.Focus();
    }

    private void SelectEncoding(EncodingChoice choice)
    {
        selectedEncoding = choice;
        ClearSearch();
        if (diff == null)
            Run(RenderPageAsync);
        else
            Run(token => RefreshGitAsync(wantDiff: true, reloadText: false, token));
        TextContent.Focus();
    }
}
