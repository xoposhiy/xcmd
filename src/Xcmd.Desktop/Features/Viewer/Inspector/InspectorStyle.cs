// @implements inspect-agent-session, open-viewers
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Xcmd.Core;

namespace Xcmd.Desktop.Features.Viewer;

internal static class InspectorStyle
{
    internal static readonly IBrush Accent = Brush.Parse("#C7B6FF");
    internal static readonly IBrush AccentSurface = Brush.Parse("#39314E");
    internal static readonly IBrush AccentEdge = Brush.Parse("#8774B6");
    internal static readonly IBrush GridLine = Brush.Parse("#303546");
    internal static readonly IBrush Subtle = Brush.Parse("#202433");
    internal static readonly IBrush MessageFill = Brush.Parse("#68528E");
    internal static readonly IBrush FailedCallSurface = Brush.Parse("#4B242C");
    private static readonly Dictionary<string, (IBrush Base, IBrush Vivid)> TargetColors = new()
    {
        ["source"] = (Brush.Parse("#87BCE5"), Brush.Parse("#39C5FF")),
        ["tests"] = (Brush.Parse("#84CFB5"), Brush.Parse("#23E1A0")),
        ["docs"] = (Brush.Parse("#C6D28F"), Brush.Parse("#BDDF2D")),
        ["build_release"] = (Brush.Parse("#E8B277"), Brush.Parse("#FFAD43")),
        ["agent_instructions"] = (Brush.Parse("#BCA4EF"), Brush.Parse("#CE9BFF")),
        ["git"] = (Brush.Parse("#C5B587"), Brush.Parse("#E6C76C")),
        ["tracker"] = (Brush.Parse("#CFA7C2"), Brush.Parse("#FF90DB")),
        ["project"] = (Brush.Parse("#E797A6"), Brush.Parse("#FF8AA3")),
        ["unknown"] = (Brush.Parse("#BAC0CF"), Brush.Parse("#DDDDDD"))
    };

    internal static IBrush Color(string target, bool vivid = false)
    {
        var pair = TargetColors.TryGetValue(target, out var colors) ? colors : TargetColors["unknown"];
        return vivid ? pair.Vivid : pair.Base;
    }

    internal static TextBlock Text([FeedbackId] string id, string value, double size = 14, IBrush? color = null, bool strong = false) =>
        new TextBlock
        {
            Text = value,
            FontSize = size,
            Foreground = color ?? UiPalette.Text,
            FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        }.WithFeedbackId(id);

    internal static PathIcon? ActionGlyph([FeedbackId] string id, string action, string target)
    {
        if (TimelineCaption.ActionIcon(action) is not { } symbol) return null;
        var icon = new PathIcon
        {
            Data = symbol.Shape,
            Foreground = Color(target),
            Width = 12,
            Height = 12,
            VerticalAlignment = VerticalAlignment.Center
        }.WithFeedbackId(id);
        AutomationProperties.SetName(icon, symbol.Name);
        return icon;
    }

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
        if (tip != null) ToolTip.SetTip(button, tip);
        return button;
    }

    internal static Button CopySessionId([FeedbackId] string buttonId, [FeedbackId] string iconId, string sessionId)
    {
        const string copyLabel = "Copy session ID";
        var copyGlyph = Geometry.Parse("M 1,1 H 10 V 2.5 H 2.5 V 11 H 1 Z M 5,4 H 15 V 15 H 5 Z M 6.5,5.5 V 13.5 H 13.5 V 5.5 Z");
        var copiedGlyph = Geometry.Parse("M 1,7 L 2.5,5.5 L 6,9 L 13,2 L 14.5,3.5 L 6,12 Z");
        var errorGlyph = Geometry.Parse("M 6,1 H 8 V 10 H 6 Z M 6,12 H 8 V 14 H 6 Z");
        var icon = new PathIcon { Data = copyGlyph, Width = 14, Height = 14 }.WithFeedbackId(iconId);
        var copy = new Button
        {
            Content = icon,
            Width = 24,
            Height = 22,
            MinHeight = 0,
            MinWidth = 0,
            Padding = default,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        }.WithFeedbackId(buttonId);
        copy.Classes.Add("quiet");
        AutomationProperties.SetName(copy, copyLabel);
        ToolTip.SetTip(copy, copyLabel);
        IDisposable? resetIcon = null;
        copy.Click += async (_, _) =>
        {
            try
            {
                var clipboard = TopLevel.GetTopLevel(copy)?.Clipboard ?? throw new InvalidOperationException();
                await clipboard.SetTextAsync(sessionId);
                await clipboard.FlushAsync();
                ShowResult(copiedGlyph, "Session ID copied");
            }
            catch (Exception error) when (error is System.Runtime.InteropServices.COMException or InvalidOperationException or NotSupportedException)
            {
                ShowResult(errorGlyph, "Could not copy the session ID");
            }
        };
        return copy;

        void ShowResult(Geometry glyph, string message)
        {
            icon.Data = glyph;
            AutomationProperties.SetItemStatus(copy, message);
            ToolTip.SetTip(copy, message);
            resetIcon?.Dispose();
            resetIcon = DispatcherTimer.RunOnce(() =>
            {
                resetIcon = null;
                icon.Data = copyGlyph;
                AutomationProperties.SetItemStatus(copy, "");
                ToolTip.SetTip(copy, copyLabel);
            }, TimeSpan.FromSeconds(1.2));
        }
    }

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
        if (ms is > 0 and < 1000) return $"{ms} ms";
        return time.TotalHours >= 1 ? $"{(long)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{(int)time.TotalMinutes}:{time.Seconds:00}";
    }

    internal static string Time(SessionTrace trace, long ms) => Duration(ms - trace.Start);

    internal static string CallDuration(TraceCall call)
    {
        if (!call.Completed) return "Unavailable";
        var duration = Math.Max(0, call.End - call.Start);
        return duration < 1000 ? $"{duration} ms" : $"{duration / 1000d:0.00} s";
    }

    internal static string ToolCallName(TraceCall call) => !string.IsNullOrWhiteSpace(call.ToolName) ? call.ToolName :
        !string.IsNullOrWhiteSpace(call.RecordType) ? call.RecordType : "Tool call";

    internal static string CallSummary(TraceCall call) => call.Classification?.Summary ?? call.Title;

    internal static string Number(long n) => n.ToString("N0");
    internal static string Usd(decimal amount) => "$" + amount.ToString(amount is > 0 and < 0.01m ? "0.00######" : "0.00",
        System.Globalization.CultureInfo.InvariantCulture);

    internal static string CostDetails(SessionResponse response)
    {
        var cost = response.Cost;
        var rows = new List<string> { response.Title, cost.Usd is { } total ? Usd(total) + " API cost" : cost.Unavailable! };
        if (!string.IsNullOrEmpty(cost.Model)) rows.Add(cost.Model);
        rows.AddRange(cost.Parts.Select(part => $"{part.Name} · {Number(part.Tokens)} tokens · {Usd(part.Usd)}"));
        if (cost.Usage?.Reasoning is { } reasoning) rows.Add($"Reasoning · {Number(reasoning)} tokens included in output");
        if (cost.Snapshot != null) rows.Add($"Standard global API rates · {cost.Snapshot}");
        return string.Join("\n", rows);
    }
}
