// @implements try-local-release, workspace-storage, release-handoff
using Avalonia.Threading;
using Xcmd.Core.Browsing;
using Xcmd.Core.Lifecycle;
using Xcmd.Core.Reader;
using Xcmd.Infrastructure.Lifecycle;
using Xcmd.Infrastructure.Reader;
using Xcmd.Infrastructure.SessionCatalog;

namespace Xcmd.Desktop.Workspace.Lifecycle;

public sealed partial class WorkspaceLifecycle : IDisposable
{
    private readonly CommanderWindow window;
    private readonly SessionStore store;
    private readonly ReleaseCatalog? releases;
    private readonly RestartProcess restart;
    private readonly DirectoryUpdates directoryUpdates;
    private readonly DirectoryAttention attention = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim saving = new(1);
    private bool checking;
    private bool closeRequested;
    private bool allowClose;
    private bool disposed;
    private string? failedRelease;
    private ViewerHandoffStore? restoredViewers;
    private InspectorHandoff[] restoredInspectors = [];
    public Task PendingWork { get; private set; } = Task.CompletedTask;
    public string? UpdateError
    {
        get; private set;
    }
    public event Action? Initialized;

    public WorkspaceLifecycle(CommanderWindow window, SessionStore store, ReleaseCatalog? releases, RestartProcess? restart = null)
    {
        this.window = window;
        this.store = store;
        this.releases = releases;
        this.restart = restart ?? new RestartProcess();
        directoryUpdates = new DirectoryUpdates(window);
        window.Feedback.ReleaseId = releases?.CurrentId ?? "development";
        window.RefreshUptime();
        window.FavoritesChanged += OnFavoritesChanged;
        window.ViewerThemeChanged += OnViewerThemeChanged;
        window.TrackPlacement();
        timer.Tick += OnTick;
    }

}
