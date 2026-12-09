// @implements agent-session-turns-spending, agent-session-failures
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Xcmd.Core;

namespace Xcmd.Desktop.Features.Viewer;

using static InspectorStyle;

internal sealed class SessionActivityList : UserControl
{
    private const int CostColumnWidth = 108;
    private sealed record Line(SessionActivityRow Row, Line? Parent, bool Expanded)
    {
        internal int Depth => Parent == null ? 0 : Parent.Depth + 1;
    }
    private static readonly IBrush WaitingBands = new DrawingBrush
    {
        TileMode = TileMode.Tile,
        SourceRect = new RelativeRect(new Rect(0, 0, 8, 8), RelativeUnit.Absolute),
        DestinationRect = new RelativeRect(new Rect(0, 0, 8, 8), RelativeUnit.Absolute),
        Drawing = new GeometryDrawing
        {
            Geometry = Geometry.Parse("M-2,10 L10,-2 M-2,2 L2,-2 M6,10 L10,6"),
            Pen = new Pen(Subtle, 3)
        }
    };
    private readonly SessionActivityReport report;
    private readonly Action changed;
    private readonly ListBox rows = new ListBox { SelectionMode = SelectionMode.Multiple }.WithFeedbackId("SessionActivity.turns");
    private readonly TextBlock empty = Text("SessionActivity.noTurns", "No user prompts or agent replies", 16, UiPalette.Secondary);
    private readonly HashSet<string> expanded = [];
    private readonly int maxBars;
    private readonly int maxRuns;
    private bool updating;
    private int dragAnchor = -1;
    private int dragEnd = -1;
    private Point dragOrigin;

    internal string Agent { get; private set; } = SessionTrace.MainAgent;
    internal SessionActivityRow[] Selection => rows.SelectedItems!.OfType<Line>().Select(line => line.Row)
        .Where(row => !row.Waiting.HasValue).ToArray();

    internal SessionActivityList(SessionActivityReport report, Action changed, InspectorHandoff? saved)
    {
        this.report = report;
        this.changed = changed;
        var counts = report.Timeline.Concat(report.AgentRows.Values.SelectMany(group => group)).Select(row => row.Counts)
            .Concat(report.Responses.Select(row => row.Counts)).ToArray();
        maxBars = counts.Select(count => Math.Max(count.Reads, count.Writes)).DefaultIfEmpty(1).Max();
        maxRuns = counts.Select(count => count.Runs).DefaultIfEmpty(1).Max();

        var layout = Grid("SessionActivity.timelineLayout", "*", "Auto,Auto,Auto,*");
        layout.RowSpacing = 4;
        Put(layout, Text("SessionActivity.traceTitle", "Trace", 23, strong: true));
        var agents = new TabStrip
        {
            ItemsPanel = new FuncTemplate<Panel?>(() => new WrapPanel { Orientation = Orientation.Horizontal }
                .WithFeedbackId("SessionActivity.agentTabWrap"))
        }.WithFeedbackId("SessionActivity.agentTabs");
        foreach (var name in report.AgentRows.Keys.Prepend(SessionTrace.MainAgent))
        {
            var tab = new TabStripItem { Content = name, MaxWidth = 232, FontSize = 16 }.WithFeedbackId("SessionActivity.agentTab");
            ToolTip.SetTip(tab, name);
            agents.Items.Add(tab);
        }
        Agent = saved?.ActivityAgent is { } agent && report.AgentRows.ContainsKey(agent) ? agent : SessionTrace.MainAgent;
        agents.SelectedItem = agents.Items.OfType<TabStripItem>().Single(item => Equals(item.Content, Agent));
        AutomationProperties.SetName(agents, "Agent");
        agents.SelectionChanged += (_, _) =>
        {
            if (agents.SelectedItem is not TabStripItem { Content: string name }) return;
            Agent = name;
            Refresh([]);
        };
        Put(layout, agents, 0, 1);
        Put(layout, ColumnHeadings(), 0, 2);
        rows.ItemTemplate = new FuncDataTemplate<Line>((line, _) => line == null ? null : Row(line));
        rows.Styles.Add(new Style(s => s.OfType<ListBoxItem>().Class("activityScope")
            .Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"))
        {
            Setters = { new Setter(ContentPresenter.BackgroundProperty, AccentSurface) }
        });
        rows.SelectionChanged += (_, _) => { if (!updating) SelectionChanged(); };
        rows.AddHandler(PointerPressedEvent, StartDrag, RoutingStrategies.Tunnel);
        rows.AddHandler(PointerMovedEvent, MoveDrag, RoutingStrategies.Tunnel);
        rows.AddHandler(PointerReleasedEvent, EndDrag, RoutingStrategies.Tunnel);
        rows.PointerCaptureLost += (_, e) => { if (ReferenceEquals(e.Source, rows)) ResetDrag(); };
        rows.ContainerPrepared += (_, e) =>
        {
            if (e.Container is ListBoxItem item && item.Content is Line line)
            {
                item.Focusable = !line.Row.Waiting.HasValue;
                item.IsHitTestVisible = !line.Row.Waiting.HasValue;
                AutomationProperties.SetName(item, line.Row.Number + " " + line.Row.Caption);
                MarkScope(item, line, Selection);
            }
        };
        empty.VerticalAlignment = VerticalAlignment.Top;
        empty.Margin = new Thickness(8);
        Put(layout, rows, 0, 3);
        Put(layout, empty, 0, 3);
        Content = Box("SessionActivity.traceSurface", layout, UiPalette.Surface, new Thickness(16, 12));

        var selection = RestoreKeys(saved?.ActivityRows);
        ExpandToSelection(Agent == SessionTrace.MainAgent ? report.Timeline : report.AgentRows[Agent], selection);
        Refresh(selection, notify: false);
    }

    internal bool ClearSelection()
    {
        if (rows.SelectedIndex < 0) return false;
        rows.SelectedItems!.Clear();
        rows.Focus();
        return true;
    }

    internal void FocusRows() => rows.Focus();

    private void Refresh(HashSet<string> keys, bool notify = true, string? anchor = null)
    {
        var source = Agent == SessionTrace.MainAgent ? report.Timeline : report.AgentRows[Agent];
        var visible = source.SelectMany(row => Visible(row, null)).ToArray();
        updating = true;
        rows.ItemsSource = visible;
        rows.IsVisible = visible.Length > 0;
        empty.IsVisible = visible.Length == 0;
        foreach (var item in visible.Where(item => keys.Contains(item.Row.Key))) rows.SelectedItems!.Add(item);
        if (anchor != null && visible.FirstOrDefault(line => line.Row.Key == anchor) is { } anchored) rows.ScrollIntoView(anchored);
        updating = false;
        if (notify) SelectionChanged();
    }

    private void SelectionChanged()
    {
        UpdateRowStyles();
        changed();
    }

    private void UpdateRowStyles()
    {
        var selected = Selection;
        foreach (var item in rows.GetVisualDescendants().OfType<ListBoxItem>())
            if (item.Content is Line line) MarkScope(item, line, selected);
    }

    private void MarkScope(ListBoxItem item, Line line, IReadOnlyList<SessionActivityRow> selection)
    {
        item.Classes.Set("activityScope", InScope(line, selection));
        if (item.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(caption =>
            caption.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.turnCaption") is { } caption)
            FitCaption(caption, line, selection);
    }

    private void FitCaption(TextBlock caption, Line line, IReadOnlyList<SessionActivityRow> selection)
    {
        var single = dragAnchor < 0 && selection.Count == 1 && selection[0].Key == line.Row.Key;
        caption.MaxLines = single ? 3 : 1;
        caption.TextWrapping = single ? TextWrapping.Wrap : TextWrapping.NoWrap;
    }

    private void StartDrag(object? sender, PointerPressedEventArgs e)
    {
        if (e.Pointer.Type != PointerType.Mouse || e.KeyModifiers != KeyModifiers.None ||
            !e.GetCurrentPoint(rows).Properties.IsLeftButtonPressed || e.Source is not Visual source ||
            source.FindAncestorOfType<Button>(includeSelf: true) != null) return;
        dragAnchor = RowIndex(source);
        dragOrigin = e.GetPosition(rows);
    }

    private int RowIndex(Visual? source) =>
        source?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { Content: Line } item ? rows.IndexFromContainer(item) : -1;

    private void MoveDrag(object? sender, PointerEventArgs e)
    {
        if (dragAnchor < 0 || !e.GetCurrentPoint(rows).Properties.IsLeftButtonPressed) return;
        var point = e.GetPosition(rows);
        if (dragEnd < 0 && Math.Abs(point.Y - dragOrigin.Y) < 4) return;
        var end = RowIndex(rows.InputHitTest(point) as Visual);
        if (end < 0 || end == dragEnd) return;
        if (dragEnd < 0) e.Pointer.Capture(rows);
        dragEnd = end;
        var first = Math.Min(dragAnchor, end);
        var last = Math.Max(dragAnchor, end);
        updating = true;
        rows.Selection.Clear();
        rows.Selection.Select(dragAnchor);
        for (var index = first; index <= last; index++)
            if (rows.Items[index] is Line { Row.Waiting: null }) rows.Selection.Select(index);
        updating = false;
        SelectionChanged();
        e.Handled = true;
    }

    private void EndDrag(object? sender, PointerReleasedEventArgs e)
    {
        var dragging = dragEnd >= 0;
        ResetDrag();
        if (!dragging) return;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void ResetDrag()
    {
        var wasPressed = dragAnchor >= 0;
        dragAnchor = dragEnd = -1;
        if (wasPressed) UpdateRowStyles();
    }

    private static bool InScope(Line line, IReadOnlyList<SessionActivityRow> selection)
    {
        for (Line? ancestor = line; ancestor != null; ancestor = ancestor.Parent)
            if (selection.Any(row => row.Key == ancestor.Row.Key)) return true;
        return false;
    }

    private IEnumerable<Line> Visible(SessionActivityRow row, Line? parent)
    {
        var line = new Line(row, parent, expanded.Contains(row.Key));
        yield return line;
        if (line.Expanded)
            foreach (var child in row.Children.SelectMany(child => Visible(child, line))) yield return child;
    }

    private HashSet<string> RestoreKeys(string[]? keys)
    {
        var set = keys?.ToHashSet() ?? [];
        if (keys == null || Agent != SessionTrace.MainAgent) return set;
        var index = 0;
        foreach (var row in report.Timeline.Where(row => row.Message?.IsUser == true))
            if (set.Contains($"turn/{++index}")) set.Add(row.Key);
        return set;
    }

    private bool ExpandToSelection(IReadOnlyList<SessionActivityRow> group, HashSet<string> keys)
    {
        var found = false;
        foreach (var row in group)
        {
            if (ExpandToSelection(row.Children, keys)) { expanded.Add(row.Key); found = true; }
            if (keys.Contains(row.Key)) found = true;
        }
        return found;
    }

    private Control Row(Line line)
    {
        var row = line.Row;
        var layout = Grid("SessionActivity.timelineRow", $"124,30,24,*,{CostColumnWidth}");
        var glyph = new SessionActionGlyph(row.Counts, maxBars, maxRuns, waiting: row.Waiting).WithFeedbackId("SessionActivity.turnGlyph");
        Put(layout, glyph);
        layout.MinHeight = 36;
        if (row.Waiting is { } gap)
        {
            layout.Background = WaitingBands;
            var wait = TimeSpan.FromMilliseconds(gap);
            var label = wait.TotalHours >= 1 ? $"{(int)wait.TotalHours} h {wait.Minutes} m" : $"{wait.Minutes} m";
            var waiting = Text("SessionActivity.waiting", row.Caption + " · " + label, 15, UiPalette.Secondary);
            Avalonia.Controls.Grid.SetColumnSpan(waiting, 2);
            Put(layout, waiting, 3);
            return layout;
        }

        var user = row.Message?.IsUser == true;
        var color = user ? UiPalette.Focus : UiPalette.Text;
        var caption = Text("SessionActivity.turnCaption", row.Number + "  " + InlineCaption(row.Caption), 17, color, user);
        FitCaption(caption, line, Selection);
        ToolTip.SetTip(caption, row.Number + "  " + row.Caption +
            (row.Counts.FailedRuns > 0 ? $" · {row.Counts.FailedRuns} failed runs" : ""));
        var role = new PathIcon
        {
            Data = user ? UserIcon : AgentIcon,
            Foreground = color,
            Width = 16,
            Height = 16,
            VerticalAlignment = VerticalAlignment.Center
        }.WithFeedbackId("SessionActivity.turnRole");
        AutomationProperties.SetName(role, user ? "User prompt" : "Agent reply");
        ToolTip.SetTip(role, AutomationProperties.GetName(role));
        Put(layout, role, 2);
        caption.Margin = new Thickness(5 + line.Depth * 12, 0, 8, 0);
        Put(layout, caption, 3);
        Put(layout, RowCost(row), 4);
        if (row.Children.Count > 0)
        {
            var toggle = Action("SessionActivity.expandAgent", line.Expanded ? "▾" : "▸", () => Toggle(line));
            toggle.Classes.Add("quiet");
            toggle.Padding = new Thickness(4, 2);
            AutomationProperties.SetName(toggle, line.Expanded ? "Collapse linked agents" : "Expand linked agents");
            ToolTip.SetTip(toggle, string.Join(", ", row.Children.Select(child => child.Message?.Agent).Distinct()));
            Put(layout, toggle, 1);
        }
        return layout;
    }

    private TextBlock RowCost(SessionActivityRow row)
    {
        var metrics = report.MeasureOwnRow(row);
        var partial = metrics.MissingCosts > 0;
        var amount = partial && metrics.ApiCost == 0
            ? null
            : (partial ? "≥" : "") + "$" + metrics.ApiCost.ToString("F2", CultureInfo.InvariantCulture);
        var text = Text("SessionActivity.turnCost", amount ?? "—", 15, UiPalette.Mark);
        text.TextAlignment = TextAlignment.Right;
        text.Margin = new Thickness(0, 0, 8, 0);
        var description = amount == null ? "API cost unavailable" : amount + " API cost";
        AutomationProperties.SetName(text, description);
        ToolTip.SetTip(text, description);
        return text;
    }

    private static Control ColumnHeadings()
    {
        var headings = Grid("SessionActivity.traceHeadings", $"*,{CostColumnWidth}");
        headings.Margin = new Thickness(8, 4, 16, 4);
        var legend = Grid("SessionActivity.legend", "*,*,*");
        legend.Width = 124;
        legend.HorizontalAlignment = HorizontalAlignment.Left;
        Put(legend, LegendLabel("SessionActivity.readLegend", "Read", SessionActionGlyph.Read));
        Put(legend, LegendLabel("SessionActivity.runLegend", "Run", SessionActionGlyph.Run), 1);
        Put(legend, LegendLabel("SessionActivity.writeLegend", "Write", SessionActionGlyph.Write), 2);
        ToolTip.SetTip(legend, "Bar length shows file actions. Circle size shows shell runs. Red circles include a failed run.");
        Put(headings, legend);
        var cost = Text("SessionActivity.traceCostHeading", "API cost", 13, UiPalette.Secondary);
        cost.TextAlignment = TextAlignment.Right;
        ToolTip.SetTip(cost, "Cost of API responses that start in this row. Linked agents have their own costs.");
        Put(headings, cost, 1);
        return headings;
    }

    private static TextBlock LegendLabel([FeedbackId] string id, string label, IBrush color)
    {
        var text = Text(id, label, 13, color);
        text.TextAlignment = TextAlignment.Center;
        return text;
    }

    private void Toggle(Line line)
    {
        var keys = Selection.Select(row => row.Key).ToHashSet();
        keys.Add(line.Row.Key);
        if (!expanded.Add(line.Row.Key)) expanded.Remove(line.Row.Key);
        Refresh(keys, anchor: line.Row.Key);
        rows.Focus();
    }

    private static readonly Geometry UserIcon = Geometry.Parse("M8,1 A3,3 0 1 1 7.99,1 Z M2,15 V12 A6,4 0 0 1 14,12 V15 Z");
    private static readonly Geometry AgentIcon = Geometry.Parse("F0 M7,1 H9 V4 H14 V6 H16 V12 H14 V15 H2 V12 H0 V6 H2 V4 H7 Z M4,7 V9 H6 V7 Z M10,7 V9 H12 V7 Z M5,11 V13 H11 V11 Z");
    private static string InlineCaption(string text) =>
        string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
