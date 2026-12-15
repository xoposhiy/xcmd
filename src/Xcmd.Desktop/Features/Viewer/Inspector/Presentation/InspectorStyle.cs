// @implements agent-session-overview, open-viewers
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Core.Sessions;

namespace Xcmd.Desktop.Features.Viewer.Inspector.Presentation;

internal static class InspectorStyle
{
    internal static readonly IBrush Accent = Brush.Parse("#C7B6FF");
    internal static readonly IBrush AccentSurface = Brush.Parse("#39314E");
    internal static readonly IBrush AccentEdge = Brush.Parse("#8774B6");
    internal static readonly IBrush GridLine = Brush.Parse("#303546");
    internal static readonly IBrush Subtle = Brush.Parse("#202433");
    internal static readonly IBrush FailedCallSurface = Brush.Parse("#4B242C");
    private static readonly Dictionary<string, IBrush> TargetColors = new()
    {
        ["source"] = Brush.Parse("#87BCE5"),
        ["tests"] = Brush.Parse("#84CFB5"),
        ["docs"] = Brush.Parse("#C6D28F"),
        ["unknown"] = Brush.Parse("#BAC0CF")
    };

    internal static IBrush Color(string target) => TargetColors.GetValueOrDefault(target) ?? TargetColors["unknown"];

    internal static TextBlock Text([FeedbackId] string id, string value, double size = 14, IBrush? color = null) =>
        new TextBlock
        {
            Text = value,
            FontSize = size,
            Foreground = color ?? UiPalette.Text,
            FontWeight = FontWeight.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        }.WithFeedbackId(id);

    internal static TextBlock Strong(this TextBlock text, bool strong = true)
    {
        if (strong)
            text.FontWeight = FontWeight.SemiBold;
        return text;
    }

    internal static TextBlock TooltipText([FeedbackId] string id, string value, double maxWidth) =>
        new TextBlock
        {
            Text = value,
            MaxWidth = maxWidth,
            MaxLines = 0,
            TextTrimming = TextTrimming.None,
            TextWrapping = TextWrapping.Wrap
        }.WithFeedbackId(id);

    internal static Button Action([FeedbackId] string id, string title, Action click, string? tip = null)
    {
        var button = new Button
        {
            Content = title,
            FontSize = 13,
            Padding = new Thickness(10, 3),
            MinHeight = 28,
            VerticalContentAlignment = VerticalAlignment.Center
        }.WithFeedbackId(id);
        button.Click += (_, _) => click();
        if (tip != null)
            ToolTip.SetTip(button, tip);
        return button;
    }

    internal static Button CopySessionId([FeedbackId] string buttonId, [FeedbackId] string iconId, string sessionId) =>
        new SessionIdCopyButton(buttonId, iconId, sessionId).Button;

    internal static Grid Grid([FeedbackId] string id, string columns, string rows = "*") =>
        new Grid { ColumnDefinitions = new ColumnDefinitions(columns), RowDefinitions = new RowDefinitions(rows) }.WithFeedbackId(id);

    internal static void Put(Grid grid, Control child, int column = 0, int row = 0)
    {
        Avalonia.Controls.Grid.SetColumn(child, column);
        Avalonia.Controls.Grid.SetRow(child, row);
        grid.Children.Add(child);
    }

    internal static StackPanel Stack([FeedbackId] string id, double spacing = 0) =>
        new StackPanel { Spacing = spacing }.WithFeedbackId(id);

    internal static Border Box([FeedbackId] string id, Control child, IBrush? fill = null, Thickness? padding = null) =>
        new Border
        {
            Child = child,
            Background = fill ?? UiPalette.Surface,
            BorderBrush = GridLine,
            BorderThickness = new Thickness(1),
            Padding = padding ?? default
        }.WithFeedbackId(id);

    internal static string Duration(long ms)
    {
        var time = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        if (ms is > 0 and < 1000)
            return $"{ms} ms";
        return time.TotalHours >= 1 ? $"{(long)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{(int)time.TotalMinutes}:{time.Seconds:00}";
    }

    internal static string ToolCallName(TraceCall call) => !string.IsNullOrWhiteSpace(call.ToolName) ? call.ToolName :
        !string.IsNullOrWhiteSpace(call.RecordType) ? call.RecordType : "Tool call";

    internal static string Number(long n) => n.ToString("N0");
}
