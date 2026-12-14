// @implements agent-session-overview, agent-session-turns-spending
using Avalonia;
using Avalonia.Controls;
using Xcmd.Core.Browsing;
using Xcmd.Core.Reader;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Features.Viewer.Inspector.Activity;
using Xcmd.Desktop.Features.Viewer.Inspector.Files;
using Xcmd.Desktop.Features.Viewer.Inspector.Presentation;
using Xcmd.Desktop.Features.Viewer.Inspector.Summary;

namespace Xcmd.Desktop.Features.Viewer.Inspector;

internal sealed class SessionActivityPage : UserControl
{
    private readonly SessionActivityReport report;
    private readonly SessionActivityHeader header;
    private readonly SessionActivityList timeline;
    private readonly SessionActivityDetails details;
    private readonly Grid panes = InspectorStyle.Grid("SessionActivity.panes", "*,1.08*", "*");
    private readonly Grid layout = InspectorStyle.Grid("SessionActivity.layout", "*", "Auto,Auto,*");
    private bool narrow;

    internal SessionActivityPage(AgentSession session, SessionActivityReport report, Action<TraceCall, ResponseUsage?, Control> showCall,
        Action<string, SessionFileCommand> useFile, InspectorHandoff? saved, FileTypes fileTypes, FileIconCache icons)
    {
        this.report = report;
        header = new SessionActivityHeader(session, report).WithFeedbackId("SessionActivity.header");
        timeline = new SessionActivityList(report, UpdateSelection, saved).WithFeedbackId("SessionActivity.timeline");
        details = new SessionActivityDetails(session, report, showCall, useFile, fileTypes, icons).WithFeedbackId("SessionActivity.details");
        panes.ColumnSpacing = 18;
        panes.RowSpacing = 16;
        InspectorStyle.Put(panes, timeline);
        InspectorStyle.Put(panes, details, 1);
        layout.Margin = new Thickness(20, 16);
        layout.RowSpacing = 12;
        InspectorStyle.Put(layout, header);
        if (report.Trace.Note is { } note)
        {
            var label = InspectorStyle.Text("SessionActivity.traceNote", note, 15, UiPalette.Secondary);
            ToolTip.SetTip(label, note);
            InspectorStyle.Put(layout, label, 0, 1);
        }
        InspectorStyle.Put(layout, panes, 0, 2);
        Content = layout;
        SizeChanged += (_, e) =>
        {
            ArrangePanes(e.NewSize.Width < 860);
            header.Compact(e.NewSize.Width < 980);
        };
        UpdateSelection();
    }

    internal void SetFileTypes(FileTypes types) => details.SetFileTypes(types);

    internal string Agent => timeline.Agent;
    internal string[] SelectionKeys => timeline.Selection.Select(row => row.Key).ToArray();
    internal int DetailTab
    {
        get => details.SelectedTab; set => details.SelectedTab = value;
    }
    internal void FocusTimeline() => timeline.FocusRows();
    internal bool ClearSelection() => timeline.ClearSelection();
    internal void SetIgnoredFiles(IReadOnlySet<string> paths) => details.SetIgnoredFiles(paths);

    private void ArrangePanes(bool compact)
    {
        if (narrow == compact)
            return;
        narrow = compact;
        panes.ColumnDefinitions = new ColumnDefinitions(compact ? "*" : "*,1.08*");
        panes.RowDefinitions = new RowDefinitions(compact ? "1.1*,*" : "*");
        Avalonia.Controls.Grid.SetColumn(details, compact ? 0 : 1);
        Avalonia.Controls.Grid.SetRow(details, compact ? 1 : 0);
    }

    private void UpdateSelection()
    {
        var selected = timeline.Selection;
        var hasSelection = selected.Length > 0;
        var responses = hasSelection ? selected.SelectMany(row => row.Responses).Distinct()
            .OrderBy(entry => entry.Start).ThenBy(entry => entry.Response.Index).ToArray() : report.Responses;
        var metrics = hasSelection ? report.Measure(responses) : report.Totals;
        header.Update(hasSelection ? responses : [], hasSelection ? metrics : null, hasSelection ? report.ActiveTime(selected) : null);
        details.Update(responses, metrics, selected);
    }
}
