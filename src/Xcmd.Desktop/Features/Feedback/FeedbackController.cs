// @implements report-control, keep-feedback, feedback-identity
using System.Threading.Channels;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Xcmd.Infrastructure.Feedback;

namespace Xcmd.Desktop.Features.Feedback;

public sealed class FeedbackController
{
    private readonly Window owner;
    private readonly FeedbackActions actions;
    private readonly Dictionary<Window, FeedbackSurface> surfaces = [];
    private PointTakenAdapter? adapter;
    private Shortcut shortcut = new("Ctrl+F12");
    private Window? origin;
    private Control? previousFocus;
    private Channel<object?>? selection;
    private bool repeatTargets;
    private bool hasTarget;
    public bool Connected => adapter != null;
    public Task TrackerStopped => adapter?.Completion ?? Task.CompletedTask;
    internal Shortcut ReportKey => shortcut;
    public string ReleaseId { get; set; } = "development";
    public bool IsPicking => surfaces.Values.Any(surface => surface.IsPicking);
    public bool IsActive => selection != null;

    internal FeedbackController(Window owner, Control content, FeedbackActions actions)
    {
        this.owner = owner;
        this.actions = actions;
        if (PointTakenAdapter.Installed)
        {
            ConnectTracker();
            AttachSurface(owner, content, actions.SetHint, actions.RestoreFocus);
        }
    }

    public bool IsPickingIn(Window window) => surfaces.TryGetValue(window, out var surface) && surface.IsPicking;

    public void Attach(Window window, Action<string>? setHint = null, Action? focusFallback = null)
    {
        if (surfaces.ContainsKey(window))
            return;
        window.Icon ??= owner.Icon;
        if (Connected)
            AttachSurface(window, window.Content as Control ?? window, setHint ?? actions.SetHint,
                previous => { if (window.IsActive && previous?.Focus() != true) focusFallback?.Invoke(); });
    }

    public void Cancel()
    {
        if (origin != null && surfaces.TryGetValue(origin, out var surface))
            surface.Cancel();
    }

    private void BeginPicking(FeedbackSurface surface)
    {
        actions.StopNameSearch();
        surface.Begin();
    }

    private void ConnectTracker()
    {
        try
        {
            shortcut = new(PointTakenAdapter.Shortcut());
        }
        catch (Exception error) { actions.Trace("Could not read the Point Taken shortcut: " + error.Message); }
        adapter = new PointTakenAdapter(new PointTakenAdapterOptions
        {
            Begin = async pick => await Dispatcher.UIThread.InvokeAsync(() => StartSelection(pick), DispatcherPriority.Background),
            Preview = async (hwnd, x, y, includeAncestors) => await Dispatcher.UIThread.InvokeAsync(() => PreviewTarget(hwnd, x, y, includeAncestors)),
            Finish = async () => await Dispatcher.UIThread.InvokeAsync(FinishSelection),
            Build = () => ReleaseId,
            Trace = actions.Trace
        });
        var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            Attach(window);
            if (origin != null && window != origin && !hasTarget)
                surfaces[origin].Cancel();
        }, RoutingStrategies.Bubble | RoutingStrategies.Direct, handledEventsToo: true);
        owner.Closed += (_, _) => { opened.Dispose(); adapter.Dispose(); };
    }

    private void AttachSurface(Window window, Control root, Action<string> hint, Action<Control?> restoreFocus)
    {
        var surface = new FeedbackSurface(new FeedbackSurfaceOptions
        {
            Window = window,
            Root = root,
            PickShortcut = ReportKey,
            SetHint = hint,
            RestoreFocus = restoreFocus
        });
        surface.PickRequested += () => RequestPick(window);
        surface.TargetSelected += (control, interactions) => SelectTarget(window, control, interactions);
        surface.PickCancelled += () => EndSelection(window);
        surfaces.Add(window, surface);
        window.Closed += (_, _) => surfaces.Remove(window);
    }

    private void RequestPick(Window window)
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
        BeginPicking(surfaces[source]);
        if (pick.Point is { } location)
        {
            if (pick.UseControl)
                surfaces[source].UseAtScreenPoint(new(location.X, location.Y), pick.RightButton);
            else
                surfaces[source].SelectAtScreenPoint(new(location.X, location.Y), pick.AncestorSourceId);
        }
        return selection.Reader;
    }
    private void SelectTarget(Window window, Control control, IReadOnlyList<FeedbackInteraction> actionsTaken)
    {
        if (origin != window || selection == null)
            return;
        try
        {
            var snapshot = TargetSnapshot(window, control, actionsTaken);
            adapter?.AllowTrackerFocus();
            hasTarget = true;
            selection.Writer.TryWrite(snapshot);
            surfaces[window].ClosePopups();
            if (repeatTargets)
                BeginPicking(surfaces[window]);
        }
        catch (Exception error) { selection.Writer.TryComplete(error); }
    }

    private object TargetSnapshot(Window window, Control control, IReadOnlyList<FeedbackInteraction> actionsTaken)
    {
        var target = FeedbackControl.Describe(control);
        return new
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
    }
    private void EndSelection(Window window)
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
            BeginPicking(surfaces[window]);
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

internal sealed record FeedbackActions(
    Action<Func<Task>> Execute,
    Action<string> SetHint,
    Action StopNameSearch,
    Action RecordActivity,
    Action<Control?> RestoreFocus,
    Action<string> Trace);
