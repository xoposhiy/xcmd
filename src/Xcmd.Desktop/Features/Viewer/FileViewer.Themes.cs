// @implements reader-themes
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xcmd.Desktop.Features.Viewer.Syntax;

namespace Xcmd.Desktop.Features.Viewer;

public sealed partial class FileViewer
{
    private readonly Dictionary<string, MenuItem> themeItems = new(StringComparer.Ordinal);

    public string ThemeId => activeTheme.Id;
    public event Action<string>? ThemeChanged;
    private ReaderSelection? menuSelection;

    private sealed record ReaderSelection(string? Text, int Caret, int Start, int End);

    private void PreserveSelectionInMenus()
    {
        Commands.AddHandler(InputElement.PointerPressedEvent, (_, _) =>
        {
            if (!Commands.IsOpen)
                menuSelection = new(TextContent.Text, TextContent.CaretIndex, TextContent.SelectionStart, TextContent.SelectionEnd);
        }, RoutingStrategies.Tunnel);
        Commands.Closed += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (!Commands.IsOpen)
                menuSelection = null;
        }, DispatcherPriority.Input);
    }

    private MenuItem BuildThemeMenu()
    {
        foreach (var theme in ReaderThemes.All)
        {
            var item = MenuCommand(theme.Name, "viewer.theme." + theme.Id, () => SelectTheme(theme.Id));
            item.ToggleType = MenuItemToggleType.Radio;
            item.GroupName = "reader-theme";
            themeItems[theme.Id] = item;
        }
        return new MenuItem { Header = "Color theme", Name = "ViewerThemes", ItemsSource = themeItems.Values }.WithFeedbackId("FileViewerWindow.Themes.BuildThemeMenu");
    }

    private void SelectTheme(string id)
    {
        var saved = menuSelection;
        ApplyTheme(id);
        ThemeChanged?.Invoke(activeTheme.Id);
        TextContent.Focus();
        if (saved != null)
            RestoreReaderSelection(activeTheme.Id, saved);
        menuSelection = null;
    }

    internal override void ApplyTheme(string? id)
    {
        var selection = new ReaderSelection(TextContent.Text, TextContent.CaretIndex, TextContent.SelectionStart, TextContent.SelectionEnd);
        activeTheme = ReaderThemes.Find(id);
        var foreground = Brush.Parse(activeTheme.Foreground);
        themeScope.RequestedThemeVariant = activeTheme.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        ApplySurfaceColors(foreground);
        ApplyDiffAppearance();
        ApplySearchColors(foreground);
        ApplyTextColors(foreground);
        foreach (var pair in themeItems)
            pair.Value.IsChecked = pair.Key == activeTheme.Id;
        RestoreReaderSelection(activeTheme.Id, selection);
        structuredReader.ApplyAccent(activeTheme.Accent);
    }

    private void ApplySurfaceColors(IBrush foreground)
    {
        var background = Brush.Parse(activeTheme.Background);
        Background = background;
        Foreground = foreground;
        viewerBody.Background = background;
        TitleBar.Background = background;
        statusBar.BorderBrush = new SolidColorBrush(Color.Parse(activeTheme.Border), 0.5);
        var accent = Color.Parse(activeTheme.Accent);
        TextContent.SelectionBrush = new SolidColorBrush(Color.FromArgb(110, accent.R, accent.G, accent.B));
        TextContent.SelectionForegroundBrush = UiContrast.SelectionText(accent, Color.Parse(activeTheme.Background));
    }

    private void ApplySearchColors(IBrush foreground)
    {
        var surface = Brush.Parse(activeTheme.Surface);
        var surfaceColor = Color.Parse(activeTheme.Surface);
        foreach (var state in new[] { "", "Focused", "PointerOver", "Disabled" })
            Search.Resources["TextControlBackground" + state] = surface;
        Search.Background = surface;
        Search.Foreground = foreground;
        Search.CaretBrush = foreground;
        Search.BorderBrush = UiContrast.Ratio(Color.Parse(activeTheme.Border), surfaceColor) >= 3
            ? Brush.Parse(activeTheme.Border) : foreground;
        Search.Resources["TextControlBorderBrushFocused"] = UiContrast.Ratio(Color.Parse(activeTheme.Accent), surfaceColor) >= 3
            ? Brush.Parse(activeTheme.Accent) : foreground;
        searchPanel.Background = surface;
    }

    private void ApplyTextColors(IBrush foreground)
    {
        foreach (var text in new[] { titlePath, Progress, readingStatus, feedbackStatus, searchStatus, information, gitStatus })
            text.Foreground = foreground;
        error.Foreground = Brush.Parse(activeTheme.IsDark ? "#ffb4ab" : "#b42318");
        Commands.Foreground = foreground;
        foreach (var root in Commands.Items.OfType<MenuItem>())
            ApplyMenuColor(root, foreground);
        foreach (var button in TitleBar.GetVisualDescendants().OfType<Button>())
            button.Foreground = foreground;
    }

    private void RestoreReaderSelection(string themeId, ReaderSelection selection) => Dispatcher.UIThread.Post(() =>
    {
        // A palette change can rebuild the focused template while a menu click is
        // being released. Restore after that input, without overwriting a new file.
        if (closed || activeTheme.Id != themeId || TextContent.Text != selection.Text)
            return;
        TextContent.CaretIndex = selection.Caret;
        TextContent.SelectionStart = selection.Start;
        TextContent.SelectionEnd = selection.End;
    }, DispatcherPriority.Input);

    private static void ApplyMenuColor(MenuItem item, IBrush foreground)
    {
        item.Foreground = foreground;
        foreach (var child in item.Items.OfType<MenuItem>())
            ApplyMenuColor(child, foreground);
    }
}
