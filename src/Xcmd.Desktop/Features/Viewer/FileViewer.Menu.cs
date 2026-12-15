// @implements open-viewers, quick-view-file, choose-view-mode, read-large-files, find-viewer-text, highlight-source, reader-themes, follow-log, open-viewed-file, read-working-file-diff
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

    private MenuItem MenuCommand(string title, string id, Action action, KeyGesture? gesture = null)
    {
        var item = new MenuItem { Header = title, Name = id, InputGesture = gesture }.WithFeedbackId("FileViewerWindow.Menu.item");
        AutomationProperties.SetAutomationId(item, id);
        item.Click += (_, _) => action();
        if (id is "viewer.edit" or "viewer.open")
        {
            item.IsEnabled = !IsDocumentReadOnly;
            ToolTip.SetTip(item, IsDocumentReadOnly ? "This Git view is read-only." : null);
        }
        return item;
    }

    internal static partial class ReaderShortcuts
    {
        internal static void BuildMenu(FileViewer reader)
        {
            var view = MenuItems(reader, "View");
            view.Add(reader.BuildThemeMenu());
            view.Add(reader.BuildSyntaxMenu());
            reader.ConfigureTextContextMenu();
            BuildEncodingItems(reader);
            reader.Commands.ItemsSource = new MenuItem[]
            {
                new MenuItem { Header = "File", ItemsSource = MenuItems(reader, "File") }.WithFeedbackId("FileViewerWindow.Menu.BuildMenu"),
                new MenuItem { Header = "View", ItemsSource = view }.WithFeedbackId("FileViewerWindow.Menu.BuildMenu.2"),
                new MenuItem { Header = "Encoding", ItemsSource = reader.encodingItems.Values }.WithFeedbackId("FileViewerWindow.Menu.BuildMenu.3"),
                new MenuItem { Header = "Search", ItemsSource = MenuItems(reader, "Search") }.WithFeedbackId("FileViewerWindow.Menu.BuildMenu.4"),
                new MenuItem { Header = "Navigate", ItemsSource = MenuItems(reader, "Navigate") }.WithFeedbackId("FileViewerWindow.Menu.BuildMenu.5")
            };
        }

        private static List<MenuItem> MenuItems(FileViewer reader, string menu)
        {
            var items = new List<MenuItem>();
            foreach (var command in Shortcuts.Where(c => c.Menu == menu && IsInMenu(reader, c)))
            {
                var item = reader.MenuCommand(command.Title, "viewer." + command.Id, () => command.Run(reader), command.Key.Gesture);
                command.Attach?.Invoke(reader, item);
                if (command.TextOnly)
                    reader.textCommands.Add(item);
                items.Add(item);
            }
            return items;
        }

        private static bool IsInMenu(FileViewer reader, ViewerCommand command)
        {
            if (command.Key == ReaderKeys.QuickViewFocus)
                return reader.IsEmbedded;
            return !reader.IsEmbedded || (command.Key != ReaderKeys.PreviousFileKey && command.Key != ReaderKeys.NextFileKey);
        }

        private static void BuildEncodingItems(FileViewer reader)
        {
            foreach (var choice in EncodingChoice.All)
            {
                var item = reader.MenuCommand(choice.Label, "viewer.encoding." + choice.CodePage, () => reader.SelectEncoding(choice));
                item.ToggleType = MenuItemToggleType.Radio;
                item.GroupName = "encoding";
                reader.encodingItems[choice.CodePage] = item;
            }
        }
    }

    private void UpdateExternalItems() => editItem.IsEnabled = openItem.IsEnabled = HasFile && !IsDocumentReadOnly;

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
