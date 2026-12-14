// @implements report-control, keep-feedback, feedback-identity
using System.Threading.Channels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Xcmd.Core.Feedback;
using Xcmd.Infrastructure.Feedback;

namespace Xcmd.Desktop.Features.Feedback;

public sealed partial class FeedbackController
{
    private PointTakenAdapter? adapter;
    private Shortcut shortcut = new("Ctrl+F12");
    private Window? origin;
    private Control? previousFocus;
    private Channel<object?>? selection;
    private bool repeatTargets;
    private bool hasTarget;
    public bool Connected => adapter != null;
    public Task TrackerStopped => adapter?.Completion ?? Task.CompletedTask;
    internal Shortcut ReportKey => Connected ? shortcut : LocalReportKey;
    internal static readonly Shortcut LocalReportKey = new("F12");

    private void ConnectTracker()
    {
        try
        {
            shortcut = new(PointTakenAdapter.Shortcut());
        }
        catch (Exception error) { actions.Trace("Could not read the Point Taken shortcut: " + error.Message); }
        adapter = new PointTakenAdapter(
            async pick => await Dispatcher.UIThread.InvokeAsync(() => StartSelection(pick), DispatcherPriority.Background),
            async (hwnd, x, y, includeAncestors) => await Dispatcher.UIThread.InvokeAsync(() => PreviewTarget(hwnd, x, y, includeAncestors)),
            async () => await Dispatcher.UIThread.InvokeAsync(FinishSelection),
            () => ReleaseId, actions.Trace);
        var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            if (!surfaces.ContainsKey(window))
                AttachTrackerWindow(window, null, null);
            if (origin != null && window != origin && !hasTarget)
                surfaces[origin].Cancel();
        }, RoutingStrategies.Bubble | RoutingStrategies.Direct, handledEventsToo: true);
        owner.Closed += (_, _) => { opened.Dispose(); adapter.Dispose(); };
    }

    private void AttachTrackerWindow(Window window, Action<string>? hint, Action? fallback)
    {
        if (surfaces.ContainsKey(window))
            return;
        surfaces[window] = new FeedbackSurface(this, window, window.Content as Control ?? window, hint ?? actions.SetHint,
            previous => { if (window.IsActive && previous?.Focus() != true) fallback?.Invoke(); });
        window.Closed += (_, _) => surfaces.Remove(window);
    }
    internal bool ShortcutMatches(KeyEventArgs e) => shortcut.Matches(e);
    internal void RequestPick(Window window)
    {
        if (IsActive || window.TryGetPlatformHandle() is not { } handle)
            return;
        actions.Execute(async () =>
        {
            try
            {
                await PointTakenAdapter.ActivateAsync(handle.Handle);
            }
            catch (Exception error) { actions.SetHint("Start Point Taken to report an issue."); actions.Trace(error.Message); }
        });
    }
    private PointTakenTarget[] PreviewTarget(long hwnd, int x, int y, bool includeAncestors)
    {
        var source = surfaces.Keys.FirstOrDefault(w => w.IsVisible && w.TryGetPlatformHandle()?.Handle == (nint)hwnd);
        return source == null ? [] : surfaces[source].PreviewAt(new(x, y), includeAncestors);
    }

    private ChannelReader<object?>? StartSelection(PointTakenPick pick)
    {
        if (IsActive)
            return null;
        var source = surfaces.Keys.FirstOrDefault(window => window.IsVisible && window.IsActive && window.IsEnabled &&
            window.TryGetPlatformHandle()?.Handle == (nint)pick.Hwnd);
        if (source == null)
            return null;
        origin = source;
        previousFocus = source.FocusManager?.GetFocusedElement() as Control;
        selection = Channel.CreateUnbounded<object?>();
        repeatTargets = pick.Repeat;
        hasTarget = false;
        surfaces[source].Begin();
        if (pick.Point is { } location)
        {
            if (pick.UseControl)
                surfaces[source].UseAtScreenPoint(new(location.X, location.Y), pick.RightButton);
            else
                surfaces[source].SelectAtScreenPoint(new(location.X, location.Y), pick.AncestorSourceId);
        }
        return selection.Reader;
    }
    internal void SelectTarget(Window window, Control control, IReadOnlyList<FeedbackInteraction> actionsTaken)
    {
        if (origin != window || selection == null)
            return;
        try
        {
            var target = DescribeInteraction(control, "Comment");
            var snapshot = new
            {
                projectId = "xcmd",
                build = ReleaseId,
                window = new
                {
                    kind = window.GetType().Name,
                    name = window == owner ? null : window.Title
                },
                target = new
                {
                    sourceId = target.ElementId,
                    sourcePath = FeedbackTarget.SourcePath(control),
                    name = repeatTargets && target.ElementName == target.ElementId ? null : target.ElementName,
                    kind = control.GetType().Name,
                    scope = FeedbackTarget.Scope(control),
                    enabled = control.IsEffectivelyEnabled ? (bool?)null : false,
                    instance = (control.DataContext as IFeedbackRow)?.Name
                },
                actionPath = actionsTaken.Count == 0 ? null : actionsTaken.Select(step => new
                {
                    sourceId = step.ElementId,
                    name = step.ElementName == step.ElementId ? null : step.ElementName
                }).ToArray(),
                context = FeedbackTarget.Context(control)
            };
            adapter?.AllowTrackerFocus();
            hasTarget = true;
            selection.Writer.TryWrite(snapshot);
            surfaces[window].ClosePopups();
            if (repeatTargets)
                surfaces[window].Begin();
        }
        catch (Exception error) { selection.Writer.TryComplete(error); }
    }
    internal void EndSelection(Window window)
    {
        if (origin != window || selection == null)
            return;
        if (!window.IsVisible)
        {
            selection.Writer.TryComplete();
            return;
        }
        if (hasTarget)
            adapter?.AllowTrackerFocus();
        selection.Writer.TryWrite(null);
        if (hasTarget && repeatTargets)
            surfaces[window].Begin();
    }
    private void FinishSelection()
    {
        var source = origin;
        origin = null;
        selection?.Writer.TryComplete();
        selection = null;
        if (source != null && surfaces.TryGetValue(source, out var surface))
        {
            surface.Cancel();
            if (source.IsActive)
                surface.RestoreFocus(previousFocus);
        }
        previousFocus = null;
        actions.RecordActivity();
    }
}
