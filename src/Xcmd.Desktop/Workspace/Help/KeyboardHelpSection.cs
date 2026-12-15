// @implements discover-shortcuts
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Xcmd.Desktop.Workspace.Help;

internal sealed class KeyboardHelpSection : StackPanel
{
    private readonly List<(Border Row, string SearchText)> entries = [];
    public string Title
    {
        get;
    }

    public KeyboardHelpSection(ShortcutTopic topic)
    {
        Title = topic.Title;
        Name = "HelpSection";
        Children.Add(new TextBlock
        {
            Name = "HelpSectionTitle",
            Text = Title,
            FontSize = 17,
            FontWeight = FontWeight.SemiBold,
            Foreground = UiPalette.Text,
            Margin = new Thickness(0, 12, 0, 4),
            TextWrapping = TextWrapping.Wrap
        }.WithFeedbackId("KeyboardHelp.sectionTitle"));
        foreach (var (keys, action) in topic.Entries)
        {
            var row = Entry(keys, action);
            entries.Add((row, SearchText($"{Title} {keys} {action}")));
            Children.Add(row);
        }
    }

    internal static string[] SearchWords(string query) =>
        SearchText(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static string SearchText(string text) => text.Replace("↑", "Up").Replace("↓", "Down")
        .Replace("←", "Left").Replace("→", "Right")
        .Replace("PgUp", "PageUp", StringComparison.OrdinalIgnoreCase)
        .Replace("PgDn", "PageDown", StringComparison.OrdinalIgnoreCase);

    internal void Filter(string[] words)
    {
        foreach (var (row, text) in entries)
            row.IsVisible = words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
        IsVisible = entries.Any(entry => entry.Row.IsVisible);
    }

    private static Border Entry(string keys, string action)
    {
        var line = new Grid { ColumnDefinitions = new("2*,3*"), ColumnSpacing = 10, Margin = new Thickness(0, 6) }.WithFeedbackId("KeyboardHelp.line");
        line.Children.Add(KeyCell(keys));
        var description = ActionText(action);
        Grid.SetColumn(description, 1);
        line.Children.Add(description);
        return new Border { BorderBrush = UiPalette.Divider, BorderThickness = new Thickness(0, 0, 0, 1), Child = line }.WithFeedbackId("KeyboardHelp.entry");
    }

    private static Border KeyCell(string keys)
    {
        var shortcut = new TextBlock
        {
            Text = keys,
            Foreground = UiPalette.Focus,
            FontWeight = FontWeight.SemiBold,
            FontSize = UiPalette.BodySize,
            TextWrapping = TextWrapping.Wrap,
        }.WithFeedbackId("KeyboardHelp.keys");
        return new Border
        {
            Child = shortcut,
            Background = UiPalette.Raised,
            Padding = new Thickness(6, 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        }.WithFeedbackId("KeyboardHelp.keyBackground");
    }

    private static TextBlock ActionText(string action) => new TextBlock
    {
        Text = action,
        FontSize = 16,
        TextWrapping = TextWrapping.Wrap,
        Foreground = UiPalette.Text,
        VerticalAlignment = VerticalAlignment.Center
    }.WithFeedbackId("KeyboardHelp.action");
}
