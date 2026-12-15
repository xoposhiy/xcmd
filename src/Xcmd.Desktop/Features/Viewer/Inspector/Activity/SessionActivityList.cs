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

namespace Xcmd.Desktop.Features.Viewer.Inspector.Activity;

using Xcmd.Core.Reader;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Viewer.Inspector.Summary;
using static Xcmd.Desktop.Features.Viewer.Inspector.Presentation.InspectorStyle;

internal sealed class SessionActivityList : UserControl
{
    private const int CostColumnWidth = 108;
    private const double MinimumCircleRadius = 1.5;
    private sealed record Line(SessionActivityRow Row, Line? Parent, bool Expanded)
    {
        internal int Depth => Parent == null ? 0 : Parent.Depth + 1;
    }
    private sealed record RowActivity(SessionContextByAction? Chart, int FailedCalls, bool HasUnmeasuredReply);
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
    private readonly IReadOnlyDictionary<string, RowActivity> rowActivity;
    private readonly double contextScale;
    private readonly TraceDragSelection drag;
    private bool updating;

    internal string Agent { get; private set; } = SessionTrace.MainAgent;
    internal SessionActivityRow[] Selection => rows.SelectedItems!.OfType<Line>().Select(line => line.Row)
        .Where(row => !row.Waiting.HasValue).ToArray();

    internal SessionActivityList(SessionActivityReport report, Action changed, InspectorHandoff? saved)
    {
        this.report = report;
        this.changed = changed;
        rowActivity = report.Timeline.Concat(report.AgentRows.Values.SelectMany(group => group))
            .ToDictionary(row => row.Key, row => MeasureRow(report, row));
        contextScale = SessionContextGlyph.ScaleFor(rowActivity.Values.Select(row => row.Chart.GetValueOrDefault()));
        Agent = saved?.ActivityAgent is { } agent && report.AgentRows.ContainsKey(agent) ? agent : SessionTrace.MainAgent;
        drag = new TraceDragSelection(rows, item => item is Line { Row.Waiting: null }, ChangeSelection, UpdateRowStyles);
        ConfigureRows();
        Content = Box("SessionActivity.traceSurface", BuildLayout(), UiPalette.Surface, new Thickness(16, 12));

        var selection = RestoreKeys(saved?.ActivityRows);
        ExpandToSelection(Agent == SessionTrace.MainAgent ? report.Timeline : report.AgentRows[Agent], selection);
        Refresh(selection, notify: false);
    }

    private Grid BuildLayout()
    {
        var layout = Grid("SessionActivity.timelineLayout", "*", "Auto,Auto,Auto,*");
        layout.RowSpacing = 4;
        Put(layout, Text("SessionActivity.traceTitle", "Trace", 23).Strong());
        Put(layout, AgentTabs(), 0, 1);
        Put(layout, ColumnHeadings(), 0, 2);
        empty.VerticalAlignment = VerticalAlignment.Top;
        empty.Margin = new Thickness(8);
        Put(layout, rows, 0, 3);
        Put(layout, empty, 0, 3);
        return layout;
    }

    private TabStrip AgentTabs()
    {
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
        agents.SelectedItem = agents.Items.OfType<TabStripItem>().Single(item => Equals(item.Content, Agent));
        AutomationProperties.SetName(agents, "Agent");
        agents.SelectionChanged += (_, _) =>
        {
            if (agents.SelectedItem is not TabStripItem { Content: string name })
                return;
            Agent = name;
            Refresh([]);
        };
        return agents;
    }

    private void ConfigureRows()
    {
        rows.ItemTemplate = new FuncDataTemplate<Line>((line, _) => line == null ? null : Row(line));
        rows.Styles.Add(new Style(s => s.OfType<ListBoxItem>().Class("activityScope")
            .Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"))
        {
            Setters = { new Setter(ContentPresenter.BackgroundProperty, AccentSurface) }
        });
        rows.SelectionChanged += (_, _) => { if (!updating) SelectionChanged(); };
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
    }

    internal bool ClearSelection()
    {
        if (rows.SelectedIndex < 0)
            return false;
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
        foreach (var item in visible.Where(item => keys.Contains(item.Row.Key)))
            rows.SelectedItems!.Add(item);
        if (anchor != null && visible.FirstOrDefault(line => line.Row.Key == anchor) is { } anchored)
            rows.ScrollIntoView(anchored);
        updating = false;
        if (notify)
            SelectionChanged();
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
            if (item.Content is Line line)
                MarkScope(item, line, selected);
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
        var single = !drag.IsPressed && selection.Count == 1 && selection[0].Key == line.Row.Key;
        caption.MaxLines = single ? 3 : 1;
        caption.TextWrapping = single ? TextWrapping.Wrap : TextWrapping.NoWrap;
    }

    private void ChangeSelection(Action change)
    {
        updating = true;
        change();
        updating = false;
        SelectionChanged();
    }

    private static bool InScope(Line line, IReadOnlyList<SessionActivityRow> selection)
    {
        for (Line? ancestor = line; ancestor != null; ancestor = ancestor.Parent)
            if (selection.Any(row => row.Key == ancestor.Row.Key))
                return true;
        return false;
    }

    private IEnumerable<Line> Visible(SessionActivityRow row, Line? parent)
    {
        var line = new Line(row, parent, expanded.Contains(row.Key));
        yield return line;
        if (line.Expanded)
            foreach (var child in row.Children.SelectMany(child => Visible(child, line)))
                yield return child;
    }

    private HashSet<string> RestoreKeys(string[]? keys)
    {
        var set = keys?.ToHashSet() ?? [];
        if (keys == null || Agent != SessionTrace.MainAgent)
            return set;
        var index = 0;
        foreach (var row in report.Timeline.Where(row => row.Message?.IsUser == true))
            if (set.Contains($"turn/{++index}"))
                set.Add(row.Key);
        return set;
    }

    private bool ExpandToSelection(IReadOnlyList<SessionActivityRow> group, HashSet<string> keys)
    {
        var found = false;
        foreach (var row in group)
        {
            if (ExpandToSelection(row.Children, keys))
            {
                expanded.Add(row.Key);
                found = true;
            }
            if (keys.Contains(row.Key))
                found = true;
        }
        return found;
    }

    private Control Row(Line line)
    {
        var row = line.Row;
        var layout = Grid("SessionActivity.timelineRow", $"{SessionContextGlyph.GraphWidth},30,36,*,{CostColumnWidth}");
        layout.MinHeight = 36;
        if (row.Waiting is { } gap)
        {
            AddWaitingLabel(layout, row, gap);
            return layout;
        }

        var activity = rowActivity[row.Key];
        if (activity.Chart is { } chart)
            Put(layout, ContextGlyph(chart, activity));
        var failure = FailureText(activity.FailedCalls);
        AddRoleIcons(layout, row, failure);
        Put(layout, Caption(line, failure), 3);
        Put(layout, RowCost(row), 4);
        if (row.Children.Count > 0)
            Put(layout, ExpandToggle(line), 1);
        return layout;
    }

    private SessionContextGlyph ContextGlyph(SessionContextByAction chart, RowActivity activity)
    {
        var tooltip = activity.HasUnmeasuredReply ? "Reply text recorded · Added context unavailable" : null;
        var radius = activity.HasUnmeasuredReply || chart.Other > 0 ? MinimumCircleRadius : 0;
        return new SessionContextGlyph(chart, contextScale, tooltip, minimumCircleRadius: radius)
            .WithFeedbackId("SessionActivity.turnGlyph");
    }

    private static string? FailureText(int failedCalls) => failedCalls switch
    {
        0 => null,
        1 => "1 failed tool call",
        _ => $"{failedCalls:N0} failed tool calls"
    };

    private static string FailureSuffix(string? failure) => failure == null ? "" : " · " + failure;

    private TextBlock Caption(Line line, string? failure)
    {
        var row = line.Row;
        var user = row.Message?.IsUser == true;
        var caption = Text("SessionActivity.turnCaption", row.Number + "  " + InlineCaption(row.Caption), 17, RoleColor(user)).Strong(user);
        FitCaption(caption, line, Selection);
        ToolTip.SetTip(caption, TooltipText("SessionActivity.fullTurnCaption", row.Number + "  " + row.Caption + FailureSuffix(failure), 600));
        caption.Margin = new Thickness(5 + line.Depth * 12, 0, 8, 0);
        return caption;
    }

    private static IBrush RoleColor(bool user) => user ? UiPalette.Focus : UiPalette.Text;

    private static void AddRoleIcons(Grid layout, SessionActivityRow row, string? failure)
    {
        var user = row.Message?.IsUser == true;
        var role = RowIcon("SessionActivity.turnRole", user ? UserIcon : AgentIcon,
            !user && failure != null ? SessionContextGlyph.Failure : RoleColor(user), (user ? "User prompt" : "Agent reply") + FailureSuffix(failure));
        role.HorizontalAlignment = HorizontalAlignment.Left;
        Put(layout, role, 2);
        if (!user || failure == null)
            return;
        var failureIcon = RowIcon("SessionActivity.turnFailure", AgentIcon, SessionContextGlyph.Failure, failure);
        failureIcon.HorizontalAlignment = HorizontalAlignment.Right;
        Put(layout, failureIcon, 2);
    }

    private static void AddWaitingLabel(Grid layout, SessionActivityRow row, double gap)
    {
        layout.Background = WaitingBands;
        var wait = TimeSpan.FromMilliseconds(gap);
        var label = wait.TotalHours >= 1 ? $"{(int)wait.TotalHours} h {wait.Minutes} m" : $"{wait.Minutes} m";
        var waiting = Text("SessionActivity.waiting", row.Caption + " · " + label, 15, UiPalette.Secondary);
        Avalonia.Controls.Grid.SetColumnSpan(waiting, 2);
        Put(layout, waiting, 3);
    }

    private Control ExpandToggle(Line line)
    {
        var toggle = Action("SessionActivity.expandAgent", line.Expanded ? "▾" : "▸", () => Toggle(line));
        toggle.Classes.Add("quiet");
        toggle.Padding = new Thickness(4, 2);
        AutomationProperties.SetName(toggle, line.Expanded ? "Collapse linked agents" : "Expand linked agents");
        ToolTip.SetTip(toggle, string.Join(", ", line.Row.Children.Select(child => child.Message?.Agent).Distinct()));
        return toggle;
    }

    private static PathIcon RowIcon([FeedbackId] string id, Geometry data, IBrush color, string label)
    {
        var icon = new PathIcon
        {
            Data = data,
            Foreground = color,
            Width = 16,
            Height = 16,
            VerticalAlignment = VerticalAlignment.Center
        }.WithFeedbackId(id);
        AutomationProperties.SetName(icon, label);
        ToolTip.SetTip(icon, label);
        return icon;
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
        legend.Width = SessionContextGlyph.GraphWidth;
        legend.HorizontalAlignment = HorizontalAlignment.Left;
        Put(legend, LegendLabel("SessionActivity.readLegend", "Read", SessionContextGlyph.Read));
        Put(legend, LegendLabel("SessionActivity.otherLegend", "Other", SessionContextGlyph.Other), 1);
        Put(legend, LegendLabel("SessionActivity.writeLegend", "Write", SessionContextGlyph.Write), 2);
        ToolTip.SetTip(legend, "Area shows added context tokens. The white circle includes runs, startup and messages.");
        Put(headings, legend);
        var cost = Text("SessionActivity.traceCostHeading", "API cost", 13, UiPalette.Secondary);
        cost.TextAlignment = TextAlignment.Right;
        ToolTip.SetTip(cost, "Cost of API responses that start in this row. Linked agents have their own costs.");
        Put(headings, cost, 1);
        return headings;
    }

    private static RowActivity MeasureRow(SessionActivityReport report, SessionActivityRow row)
    {
        var metrics = report.Measure(row.Responses);
        var total = metrics.ContextTokensAdded;
        var unmeasuredReply = total == 0 && row.Message is { IsUser: false } reply && !string.IsNullOrWhiteSpace(reply.Text);
        if (metrics.ToolCalls == 0)
        {
            SessionContextByAction? chart = total > 0 || unmeasuredReply ? new(0, 0, total) : null;
            return new(chart, 0, unmeasuredReply);
        }

        var context = metrics.ContextByAction with
        {
            Other = metrics.ContextByAction.Other + metrics.StartupContextTokens
        };
        return new(context, row.Responses.Sum(entry => entry.Calls.Count(call => call.Failed)), unmeasuredReply);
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
        if (!expanded.Add(line.Row.Key))
            expanded.Remove(line.Row.Key);
        Refresh(keys, anchor: line.Row.Key);
        rows.Focus();
    }

    private static readonly Geometry UserIcon = Geometry.Parse("M8,1 A3,3 0 1 1 7.99,1 Z M2,15 V12 A6,4 0 0 1 14,12 V15 Z");
    private static readonly Geometry AgentIcon = Geometry.Parse("F0 M7,1 H9 V4 H14 V6 H16 V12 H14 V15 H2 V12 H0 V6 H2 V4 H7 Z M4,7 V9 H6 V7 Z M10,7 V9 H12 V7 Z M5,11 V13 H11 V11 Z");
    private static string InlineCaption(string text) =>
        string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
