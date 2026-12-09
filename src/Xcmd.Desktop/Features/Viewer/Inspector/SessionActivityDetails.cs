// @implements agent-session-turns-spending, agent-session-file-actions, agent-session-failures
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Core;

namespace Xcmd.Desktop.Features.Viewer;

using static InspectorStyle;

internal sealed class SessionActivityDetails : UserControl
{
    private const int CallContextWidth = 142;
    private const int CallContextBarWidth = 56;
    private sealed record CallLine(SessionResponseActivity Entry, TraceCall Call);
    private enum Section { Message, Tree, ReadOrder, Calls }

    private readonly SessionTrace trace;
    private readonly decimal largestCallContext;
    private readonly Action<TraceCall, Control> showCall;
    private readonly Border panel;
    private readonly TextBlock totals = Text("SessionActivity.scopeMetrics", "", 16);
    private readonly Run scopeContext = new() { Foreground = UiPalette.Focus };
    private readonly Run scopeContextLabel = new();
    private readonly Run scopeCost = new() { Foreground = UiPalette.Mark };
    private readonly Run scopeCostLabel = new();
    private readonly Run scopeCounts = new() { Foreground = UiPalette.Secondary };
    private readonly SessionActivityFileList files;
    private readonly TabControl modes = new TabControl().WithFeedbackId("SessionActivity.detailTabs");
    private readonly ListBox calls = new ListBox { Background = Brushes.Transparent }.WithFeedbackId("SessionActivity.calls");
    private readonly Grid callTable = Grid("SessionActivity.callTable", "*", "Auto,*");
    private readonly ContentControl detail = new ContentControl().WithFeedbackId("SessionActivity.detailContent");
    private readonly TextBlock messageHeading = Text("SessionActivity.messageTitle", "", 18, strong: true);
    private readonly TextBox messageText = new TextBox
    {
        FontSize = 17,
        AcceptsReturn = true,
        IsReadOnly = true,
        TextWrapping = TextWrapping.Wrap,
        VerticalContentAlignment = VerticalAlignment.Top,
        Padding = new Thickness(12, 10)
    }.WithFeedbackId("SessionActivity.messageText");
    private readonly Grid message = Grid("SessionActivity.message", "*", "Auto,*");
    private IReadOnlyList<SessionResponseActivity> current = [];
    private string? messageKey;

    internal SessionActivityDetails(AgentSession session, SessionActivityReport report, Action<TraceCall, Control> showCall,
        Action<string, SessionFileCommand> useFile)
    {
        trace = report.Trace;
        largestCallContext = report.Responses.Select(entry => entry.ContextPerCall.Tokens).DefaultIfEmpty().Max();
        this.showCall = showCall;
        files = new SessionActivityFileList(session, useFile).WithFeedbackId("SessionActivity.fileList");
        var body = Grid("SessionActivity.detailLayout", "*", "Auto,Auto,*");
        body.RowSpacing = 8;
        Put(body, Text("SessionActivity.detailsTitle", "Details", 23, strong: true));
        totals.TextWrapping = TextWrapping.Wrap;
        totals.TextTrimming = TextTrimming.None;
        totals.Inlines!.AddRange([scopeContext, scopeContextLabel, new Run("  ·  ") { Foreground = UiPalette.Secondary }, scopeCost, scopeCostLabel, scopeCounts]);
        Put(body, totals, 0, 1);
        calls.ItemTemplate = new FuncDataTemplate<CallLine>((line, _) => line == null ? null : CallRow(line));
        ScrollViewer.SetHorizontalScrollBarVisibility(calls, ScrollBarVisibility.Disabled);
        Put(callTable, CallHeadings());
        Put(callTable, calls, 0, 1);
        AddTab("SessionActivity.messageTab", "Message");
        AddTab("SessionActivity.treeTab", "File tree");
        AddTab("SessionActivity.readOrderTab", "Read order");
        AddTab("SessionActivity.callsTab", "Tool Calls");

        message.RowSpacing = 8;
        message.Margin = new Thickness(0, 4, 0, 0);
        ScrollViewer.SetVerticalScrollBarVisibility(messageText, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(messageText, "Full message text");
        Put(message, messageHeading);
        Put(message, messageText, 0, 1);

        var layout = Grid("SessionActivity.detailModes", "*", "Auto,*");
        Put(layout, modes);
        Put(layout, detail, 0, 1);
        Put(body, layout, 0, 2);
        modes.SelectedIndex = (int)Section.Tree;
        modes.SelectionChanged += (_, e) => { if (ReferenceEquals(e.Source, modes)) ShowMode(); };
        panel = Box("SessionActivity.detailSurface", body, UiPalette.Surface, new Thickness(16, 12));
        panel.AddHandler(PointerPressedEvent, (_, _) => files.DismissFileError(), RoutingStrategies.Tunnel);
        panel.AddHandler(PointerWheelChangedEvent, (_, _) => files.DismissFileError(), RoutingStrategies.Tunnel);
        panel.AddHandler(KeyDownEvent, (_, _) => files.DismissFileError(), RoutingStrategies.Tunnel);
        Content = panel;
    }

    private void AddTab([FeedbackId] string id, string title) =>
        modes.Items.Add(new TabItem { Header = title, FontSize = 16 }.WithFeedbackId(id));

    internal int SelectedTab { get => modes.SelectedIndex; set => modes.SelectedIndex = value; }

    internal void SetIgnoredFiles(IReadOnlySet<string> paths) => files.SetIgnored(paths);

    internal void Update(IReadOnlyList<SessionResponseActivity> selection, SessionActivityMetrics metrics, SessionActivityRow[] rows)
    {
        current = selection;
        panel.Background = rows.Length > 0 ? AccentSurface : UiPalette.Surface;
        panel.BorderBrush = rows.Length > 0 ? AccentEdge : UiPalette.Divider;
        var context = SessionActivityHeader.SetMetric(scopeContext, scopeContextLabel, SessionActivityHeader.ContextAmount(metrics), "Context");
        var cost = SessionActivityHeader.SetMetric(scopeCost, scopeCostLabel, SessionActivityHeader.CostAmount(metrics), "API cost");
        scopeCounts.Text = "  ·  " +
            $"{Count(metrics.Responses, "API call")}  ·  {Count(metrics.ToolCalls, "tool call")}";
        var summary = $"{context}  ·  {cost}{scopeCounts.Text}";
        AutomationProperties.SetName(totals, summary);
        ToolTip.SetTip(totals, summary + "\nContext follows recorded activity. API cost is counted where each response starts.");
        files.SetFiles(SessionActivityFiles.For(trace, selection));
        SetMessage(rows.Length == 1 ? rows[0] : null);
        ShowMode();
    }

    private void SetMessage(SessionActivityRow? row)
    {
        if (row?.Message is { } text)
        {
            if (messageKey == row.Key) return;
            messageKey = row.Key;
            messageHeading.Text = $"{row.Number}  {(text.IsUser ? "User prompt" : "Agent reply")}";
            messageText.IsVisible = true;
            messageText.Text = text.Text;
            messageText.CaretIndex = 0;
            messageText.SelectionStart = 0;
            messageText.SelectionEnd = 0;
            return;
        }

        messageKey = null;
        messageHeading.Text = "Select one row in Trace to read its message.";
        messageText.IsVisible = false;
        messageText.Text = "";
    }

    private static string Count(int count, string label) => $"{count:N0} {label}{(count == 1 ? "" : "s")}";

    private void ShowMode()
    {
        switch ((Section)modes.SelectedIndex)
        {
            case Section.Message:
                detail.Content = message;
                break;
            case Section.Calls:
                ShowCalls();
                break;
            default:
                files.UseReadOrder(modes.SelectedIndex == (int)Section.ReadOrder);
                detail.Content = files;
                break;
        }
    }

    private void ShowCalls()
    {
        calls.ItemsSource = current.SelectMany(entry => entry.Calls.Select(call => new CallLine(entry, call)))
            .OrderBy(line => line.Call.Start).ThenBy(line => line.Call.EmissionOrder).ToArray();
        detail.Content = callTable;
    }

    private static Grid CallHeadings()
    {
        var headings = Grid("SessionActivity.callHeadings", $"*,{CallContextWidth}");
        headings.Margin = new Thickness(20, 0, 20, 2);
        Put(headings, Text("SessionActivity.callHeading", "Tool call", 13, UiPalette.Secondary));
        var context = Text("SessionActivity.callContextHeading", "Added context", 13, UiPalette.Secondary);
        context.TextAlignment = TextAlignment.Right;
        ToolTip.SetTip(context, "New input and output tokens, split evenly among calls in the same API response.\n" +
            "Bar widths use a square-root scale across the session so small shares remain visible.");
        Put(headings, context, 1);
        return headings;
    }

    private Control CallRow(CallLine line)
    {
        var call = line.Call;
        var number = line.Entry.ToolBatchNumber ?? line.Entry.Number;
        var status = call.Completed ? "" : "Pending";
        var title = ToolCallCaption.For(call);
        var actions = CallActions(call);
        var actionNames = string.Join(", ", actions.Select(action => action.Name));
        var caption = number + "  " + title + (status.Length > 0 ? "  ·  " + status : "");
        var label = Text("SessionActivity.callText",
            string.Join(' ', caption.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)), 16);
        var button = new Button
        {
            Content = label,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 2)
        }.WithFeedbackId("SessionActivity.call");
        button.Classes.Add("quiet");
        AutomationProperties.SetName(button, (number + " " + title + " " + status).TrimEnd());
        AutomationProperties.SetHelpText(button, actionNames);
        if (call.Failed) AutomationProperties.SetItemStatus(button, "Failed");
        ToolTip.SetTip(button, (call.Failed ? "Failed\n" : "") + actionNames + "\n" + (call.Evidence ?? call.Title));
        button.Click += (_, _) => showCall(call, this);

        var row = Grid("SessionActivity.callRow", $"*,{CallContextWidth}");
        if (call.Failed) row.Background = FailedCallSurface;
        Put(row, button);
        Put(row, CallContext(line.Entry, actions), 1);
        return row;
    }

    private static List<(string Name, IBrush Color)> CallActions(TraceCall call)
    {
        var counts = SessionActionCounts.For(call);
        var actions = new List<(string Name, IBrush Color)>(3);
        if (counts.Reads > 0) actions.Add(("Read", SessionActionGlyph.Read));
        if (counts.Writes > 0) actions.Add(("Write", SessionActionGlyph.Write));
        if (counts.Runs > 0) actions.Add(("Execute", SessionActionGlyph.Run));
        if (actions.Count == 0) actions.Add(("Other", UiPalette.Secondary));
        return actions;
    }

    private static Control ActionStripe(List<(string Name, IBrush Color)> actions, double width)
    {
        var stripe = new UniformGrid
        {
            Columns = 1,
            Width = width,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 2),
            IsHitTestVisible = false
        }.WithFeedbackId("SessionActivity.callActionStripe");
        foreach (var action in actions)
        {
            stripe.Children.Add(new Border { Background = action.Color }.WithFeedbackId("SessionActivity.callActionColor"));
        }
        return stripe;
    }

    private Control CallContext(SessionResponseActivity entry, List<(string Name, IBrush Color)> actions)
    {
        var (tokens, complete) = entry.ContextPerCall;
        var count = entry.Response.Calls.Count;
        var amount = SessionActivityHeader.ContextAmount(tokens, complete);
        var value = amount == null ? "—" : count > 1 && complete ? "≈" + amount : amount;
        var label = Text("SessionActivity.callContext", value, 15);
        label.TextAlignment = TextAlignment.Right;
        var description = amount == null ? "Added context unavailable" : $"{amount} tokens added";
        if (amount != null && count > 1) description += $" (equal share across {count} tool calls)";
        AutomationProperties.SetName(label, description);
        ToolTip.SetTip(label, description);

        var cell = Grid("SessionActivity.callContextCell", $"{CallContextBarWidth},*");
        cell.Margin = new Thickness(0, 0, 8, 0);
        cell.ColumnSpacing = 8;
        var ratio = largestCallContext == 0 ? 0 : (double)(tokens / largestCallContext);
        Put(cell, ActionStripe(actions, Math.Max(3, CallContextBarWidth * Math.Sqrt(ratio))));
        Put(cell, label, 1);
        return cell;
    }
}
