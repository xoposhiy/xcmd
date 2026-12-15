// @implements agent-session-turns-spending, agent-session-file-actions, agent-session-failures
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Xcmd.Desktop.Features.Viewer.Inspector.Activity;

using Xcmd.Core.Browsing;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Viewer.Inspector.Files;
using Xcmd.Desktop.Features.Viewer.Inspector.Presentation;
using Xcmd.Desktop.Features.Viewer.Inspector.Summary;
using static Xcmd.Desktop.Features.Viewer.Inspector.Presentation.InspectorStyle;

internal sealed class SessionActivityDetails : UserControl
{
    private sealed record CallLine(SessionResponseActivity Entry, TraceCall Call);
    private enum Section
    {
        Message, Tree, ReadOrder, Calls
    }

    private readonly SessionActivityReport report;
    private readonly double callContextScale;
    private readonly Action<TraceCall, ResponseUsage?, Control> showCall;
    private readonly Border panel;
    private readonly SessionActivityFileList files;
    private readonly TabControl modes = new TabControl().WithFeedbackId("SessionActivity.detailTabs");
    private readonly ListBox calls = new ListBox { Background = Brushes.Transparent }.WithFeedbackId("SessionActivity.calls");
    private readonly Grid callTable = Grid("SessionActivity.callTable", "*", "Auto,*");
    private readonly ContentControl detail = new ContentControl().WithFeedbackId("SessionActivity.detailContent");
    private readonly TextBlock messageHeading = Text("SessionActivity.messageTitle", "", 18).Strong();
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

    internal SessionActivityDetails(SessionActivityReport report, Action<TraceCall, ResponseUsage?, Control> showCall, SessionFileServices fileServices)
    {
        this.report = report;
        callContextScale = SessionContextGlyph.ScaleFor(report.ToolResults.Select(pair =>
            SessionContextByAction.For(pair.Key, pair.Value.Tokens)));
        this.showCall = showCall;
        files = new SessionActivityFileList(fileServices).WithFeedbackId("SessionActivity.fileList");
        BuildCallTable();
        BuildMessage();
        AddTab("SessionActivity.messageTab", "Message");
        AddTab("SessionActivity.treeTab", "File tree");
        AddTab("SessionActivity.readOrderTab", "Read order");
        AddTab("SessionActivity.callsTab", "Tool Calls");
        modes.SelectedIndex = (int)Section.Tree;
        modes.SelectionChanged += (_, e) => { if (ReferenceEquals(e.Source, modes)) ShowMode(); };
        panel = Box("SessionActivity.detailSurface", BuildBody(), UiPalette.Surface, new Thickness(16, 12));
        DismissFileErrorOnInput();
        Content = panel;
    }

    private Grid BuildBody()
    {
        var body = Grid("SessionActivity.detailLayout", "*", "Auto,*");
        body.RowSpacing = 8;
        Put(body, Text("SessionActivity.detailsTitle", "Details", 23).Strong());
        var layout = Grid("SessionActivity.detailModes", "*", "Auto,*");
        Put(layout, modes);
        Put(layout, detail, 0, 1);
        Put(body, layout, 0, 1);
        return body;
    }

    private void BuildCallTable()
    {
        calls.ItemTemplate = new FuncDataTemplate<CallLine>((line, _) => line == null ? null : CallRow(line));
        ScrollViewer.SetHorizontalScrollBarVisibility(calls, ScrollBarVisibility.Disabled);
        Put(callTable, CallHeadings());
        Put(callTable, calls, 0, 1);
    }

    private void BuildMessage()
    {
        message.RowSpacing = 8;
        message.Margin = new Thickness(0, 4, 0, 0);
        ScrollViewer.SetVerticalScrollBarVisibility(messageText, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(messageText, "Full message text");
        Put(message, messageHeading);
        Put(message, messageText, 0, 1);
    }

    private void DismissFileErrorOnInput()
    {
        panel.AddHandler(PointerPressedEvent, (_, _) => files.DismissFileError(), RoutingStrategies.Tunnel);
        panel.AddHandler(PointerWheelChangedEvent, (_, _) => files.DismissFileError(), RoutingStrategies.Tunnel);
        panel.AddHandler(KeyDownEvent, (_, _) => files.DismissFileError(), RoutingStrategies.Tunnel);
    }

    private void AddTab([FeedbackId] string id, string title) =>
        modes.Items.Add(new TabItem { Header = title, FontSize = 16 }.WithFeedbackId(id));

    internal int SelectedTab
    {
        get => modes.SelectedIndex; set => modes.SelectedIndex = value;
    }

    internal void SetIgnoredFiles(IReadOnlySet<string> paths) => files.SetIgnored(paths);

    internal void SetFileTypes(FileTypes types) => files.SetFileTypes(types);

    internal void Update(IReadOnlyList<SessionResponseActivity> selection, SessionActivityMetrics metrics, SessionActivityRow[] rows)
    {
        files.SetFiles(SessionActivityFiles.For(report.Trace, selection, report.CallContext),
            metrics.ContextTokensAdded, scopeChanged: !current.SequenceEqual(selection));
        current = selection;
        panel.Background = rows.Length > 0 ? AccentSurface : UiPalette.Surface;
        panel.BorderBrush = rows.Length > 0 ? AccentEdge : UiPalette.Divider;
        SetMessage(rows.Length == 1 ? rows[0] : null);
        ShowMode();
    }

    private void SetMessage(SessionActivityRow? row)
    {
        if (row?.Message is { } text)
        {
            if (messageKey == row.Key)
                return;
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
        var headings = Grid("SessionActivity.callHeadings", $"{SessionContextGlyph.GraphWidth},*");
        headings.Margin = new Thickness(8, 0, 8, 2);
        var context = Text("SessionActivity.callContextHeading", "Added context", 13, UiPalette.Secondary);
        context.TextAlignment = TextAlignment.Center;
        ToolTip.SetTip(context, "Area shows new input tokens from tool results. Results received together share the measured tokens equally.\n" +
            "The left blue bar shows reads, the right orange bar shows writes, and the white circle shows other actions.");
        Put(headings, context);
        var heading = Text("SessionActivity.callHeading", "Tool call", 13, UiPalette.Secondary);
        heading.Margin = new Thickness(8, 0, 0, 0);
        Put(headings, heading, 1);
        return headings;
    }

    private Control CallRow(CallLine line)
    {
        var row = Grid("SessionActivity.callRow", $"{SessionContextGlyph.GraphWidth},*");
        if (line.Call.Failed)
            row.Background = FailedCallSurface;
        Put(row, CallContext(line.Call));
        Put(row, CallButton(line), 1);
        return row;
    }

    private Button CallButton(CallLine line)
    {
        var call = line.Call;
        var number = line.Entry.ToolBatchNumber ?? line.Entry.Number;
        var status = call.Completed ? "" : "Pending";
        var title = ToolCallCaption.For(call);
        var actionNames = CallActions(call);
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
        if (call.Failed)
            AutomationProperties.SetItemStatus(button, "Failed");
        ToolTip.SetTip(button, (call.Failed ? "Failed\n" : "") + actionNames + "\n" + (call.Evidence ?? call.Title));
        button.Click += (_, _) => showCall(call, line.Entry.Response.Cost.Usage, this);
        return button;
    }

    private static string CallActions(TraceCall call)
    {
        var counts = SessionActionCounts.For(call);
        var actions = new List<string>(3);
        if (counts.Reads > 0)
            actions.Add("Read");
        if (counts.Writes > 0)
            actions.Add("Write");
        if (counts.Runs > 0)
            actions.Add("Execute");
        return actions.Count == 0 ? "Other" : string.Join(", ", actions);
    }

    private Control CallContext(TraceCall call)
    {
        var chart = default(SessionContextByAction);
        var description = "Added context unavailable";
        if (report.ToolResults.TryGetValue(call, out var result))
        {
            chart = SessionContextByAction.For(call, result.Tokens);
            description = SessionContextGlyph.Describe(chart);
            if (result.ResultCount > 1)
                description = $"≈{description}\nEqual share across {result.ResultCount} tool results.";
        }
        return new SessionContextGlyph(chart, callContextScale, description).WithFeedbackId("SessionActivity.callContext");
    }
}
