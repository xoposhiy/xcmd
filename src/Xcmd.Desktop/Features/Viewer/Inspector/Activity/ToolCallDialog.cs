// @implements agent-session-file-actions, agent-session-failures
using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace Xcmd.Desktop.Features.Viewer.Inspector.Activity;

using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Viewer.Inspector.Presentation;
using static Xcmd.Desktop.Features.Viewer.Inspector.Presentation.InspectorStyle;

internal sealed class ToolCallDialog : Window
{
    internal ToolCallDialog(TraceCall call, ResponseUsage? usage, Control? details = null)
    {
        Title = "Tool call";
        Width = 820;
        Height = 550;
        MinWidth = 360;
        MinHeight = 280;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        if (details != null)
            PlaceBesideDetails(details);

        var layout = Grid("SessionInspector.toolCallDialogContent", "*", "Auto,*");
        layout.Margin = UiPalette.FormMargin;
        layout.RowSpacing = 10;
        Put(layout, CallHeader(call, usage));
        var tabs = BuildTabs(call, openInput: details != null);
        Put(layout, tabs, 0, 1);
        Content = layout;
        Opened += (_, _) => (tabs.SelectedItem as TabItem)?.Focus();
    }

    private void PlaceBesideDetails(Control details)
    {
        Width = 1100;
        Height = 720;
        if (GetTopLevel(details) is not Window owner)
            return;
        var anchor = details.PointToScreen(default);
        var screen = owner.Screens.ScreenFromPoint(anchor) ?? owner.Screens.ScreenFromWindow(owner);
        if (screen == null)
            return;

        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        var inset = (int)Math.Ceiling(16 * scale);
        var left = Math.Clamp(owner.PointToScreen(default).X + inset, area.X, area.Right);
        var spaceBesideDetails = (anchor.X - left - inset) / scale;
        var maxWidth = area.Width / scale - 32;
        Width = Math.Min(Width, Math.Min(Math.Max(850, spaceBesideDetails), maxWidth));
        Height = Math.Min(Height, area.Height / scale - 32);
        Width = Math.Max(Width, MinWidth);
        Height = Math.Max(Height, MinHeight);

        var right = area.Right - (int)Math.Ceiling(Width * scale) - inset;
        var bottom = area.Bottom - (int)Math.Ceiling(Height * scale) - inset;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(Math.Clamp(left, area.X, Math.Max(area.X, right)),
            Math.Clamp(anchor.Y, area.Y, Math.Max(area.Y, bottom)));
    }

    private static Control CallHeader(TraceCall call, ResponseUsage? usage)
    {
        var info = Grid("SessionInspector.toolCallFields", "140,*", "");
        info.ColumnSpacing = 10;
        info.RowSpacing = 4;
        info.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Put(info, CallCaption(call));
        AddRow(info, FieldLabel("SessionInspector.toolCallAgentLabel", "Agent", UiPalette.Secondary),
            SelectableValue("SessionInspector.toolCallAgent", call.Agent));
        if (!string.IsNullOrWhiteSpace(call.WorkingDirectory))
            AddRow(info, FieldLabel("SessionInspector.toolCallDirectoryLabel", "Working directory", UiPalette.Secondary),
                SelectableValue("SessionInspector.toolCallDirectory", call.WorkingDirectory));
        AddRow(info, FieldLabel("SessionInspector.toolCallUsageLabel", "API response usage", UiPalette.Secondary),
            SelectableValue("SessionInspector.toolCallUsage", UsageText(usage)));
        return new ScrollViewer
        {
            Content = info,
            Background = Subtle,
            Padding = new Thickness(10, 8),
            MaxHeight = 192,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        }.WithFeedbackId("SessionInspector.toolCallMetadata");
    }

    private static SelectableTextBlock CallCaption(TraceCall call)
    {
        var caption = new SelectableTextBlock
        {
            Text = ToolCallCaption.For(call),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            Foreground = UiPalette.Text,
            Margin = new Thickness(0, 0, 0, 4)
        }.WithFeedbackId("SessionInspector.toolCallCaption");
        Avalonia.Controls.Grid.SetColumnSpan(caption, 2);
        return caption;
    }

    private static TextBlock FieldLabel([FeedbackId] string id, string label, IBrush? color = null)
    {
        var text = Text(id, label, 13, color);
        text.VerticalAlignment = VerticalAlignment.Top;
        return text;
    }

    private static SelectableTextBlock SelectableValue([FeedbackId] string id, string value) =>
        new SelectableTextBlock
        {
            Text = value,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Foreground = UiPalette.Text
        }.WithFeedbackId(id);

    private static void AddRow(Grid table, Control label, Control value)
    {
        var row = table.RowDefinitions.Count;
        table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Put(table, label, 0, row);
        Put(table, value, 1, row);
    }

    private static string UsageText(ResponseUsage? usage)
    {
        if (usage == null)
            return "No token usage recorded.";

        var writes = usage.CacheWrites.Values.Sum(tokens => (decimal)tokens);
        var input = usage.Input + (decimal)usage.CacheRead + writes;
        var durations = usage.CacheWrites.Select(pair => $"{pair.Value:N0} ({(pair.Key.Length > 0 ? pair.Key : "unknown duration")})");
        var cacheWrites = usage.CacheWrites.Count == 0 ? $"{writes:N0}" : $"{writes:N0} [{string.Join(", ", durations)}]";
        var reasoning = usage.Reasoning is { } tokens ? $"{tokens:N0}" : "unavailable";
        return $"Input {input:N0}  ·  Uncached {usage.Input:N0}  ·  Cache read {usage.CacheRead:N0}  ·  Cache write {cacheWrites}\n" +
            $"Output {usage.Output:N0}  ·  Reasoning within output {reasoning}";
    }

    private static TabControl BuildTabs(TraceCall call, bool openInput)
    {
        var inputText = openInput && !call.IsStandaloneJavaScript ? FormatJson(call.Input) : call.Input;
        var input = Payload("SessionInspector.toolCallInputTab", "SessionInspector.toolCallInput", "Input", inputText);
        var output = Payload("SessionInspector.toolCallOutputTab", "SessionInspector.toolCallOutput", "Output", call.Output);
        var tabs = new TabControl().WithFeedbackId("SessionInspector.toolCallTabs");
        tabs.Items.Add(input);
        tabs.Items.Add(output);
        tabs.Items.Add(new TabItem { Header = "Files", Content = CallFiles(call.Files), FontSize = 13 }
            .WithFeedbackId("SessionInspector.toolCallFilesTab"));
        tabs.SelectedItem = openInput || string.IsNullOrEmpty(call.Output) ? input : output;
        return tabs;
    }

    private static Control CallFiles(IReadOnlyList<TraceFile> files)
    {
        if (files.Count == 0)
        {
            var empty = Text("SessionInspector.toolCallFilesEmpty", "No files recognized.", 13, UiPalette.Secondary);
            empty.Margin = new Thickness(8, 12, 8, 0);
            return empty;
        }

        var table = Grid("SessionInspector.toolCallFilesTable", "80,*", "Auto");
        table.ColumnSpacing = 10;
        table.RowSpacing = 6;
        Put(table, Text("SessionInspector.toolCallFileActionHeading", "Action", 13, UiPalette.Secondary));
        Put(table, Text("SessionInspector.toolCallFilePathHeading", "File", 13, UiPalette.Secondary), 1);
        foreach (var file in files)
            AddRow(table, FieldLabel("SessionInspector.toolCallFileAction", file.DisplayAction),
                SelectableValue("SessionInspector.toolCallFilePath", file.Path));

        return new ScrollViewer
        {
            Content = table,
            Padding = new Thickness(8),
            Margin = new Thickness(0, 8, 0, 0),
            Background = Subtle,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        }.WithFeedbackId("SessionInspector.toolCallFiles");
    }

    private static string? FormatJson(string? text)
    {
        if (text == null || text.AsSpan().TrimStart() is not ['{' or '[', ..])
            return text;
        try
        {
            using var document = JsonDocument.Parse(text);
            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                document.RootElement.WriteTo(writer);
            return Encoding.UTF8.GetString(buffer.WrittenSpan);
        }
        catch (JsonException)
        {
            return text;
        }
    }

    private static TabItem Payload([FeedbackId] string tabId, [FeedbackId] string fieldId, string label, string? value)
    {
        var hasValue = !string.IsNullOrEmpty(value);
        var field = new TextBox
        {
            Text = value,
            PlaceholderText = $"No {label.ToLowerInvariant()} recorded.",
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 15,
            Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(8),
            VerticalAlignment = VerticalAlignment.Stretch,
            Focusable = hasValue
        }.WithFeedbackId(fieldId);
        AutomationProperties.SetName(field, label);
        ScrollViewer.SetVerticalScrollBarVisibility(field, ScrollBarVisibility.Auto);
        return new TabItem { Header = label, Content = field, FontSize = 13 }.WithFeedbackId(tabId);
    }
}
