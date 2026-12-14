// @implements reusable-file-viewer, open-viewers, read-working-file-diff
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Interactivity;
using Xcmd.Core.Lifecycle;
using Xcmd.Core.Reader;
using Xcmd.Desktop.Features.Feedback;

namespace Xcmd.Desktop.Features.Viewer.Hosting;

public sealed class FileViewerWindow : Window
{
    private const uint KeyDownMessage = 0x0100;
    private const uint SystemKeyDownMessage = 0x0104;
    private readonly WorkspaceWindowPlacement placement;
    private readonly string[] paths;
    private readonly ViewerDocument? document;

    public FileViewer Reader
    {
        get;
    }
    internal string WorkingDirectory { get; init; } = "";

    public FileViewerWindow(string[] paths, int index, IViewerFiles files, FeedbackController feedback,
        Func<string, Task> edit, Func<string, Task> open, string themeId = "dark", ViewerDocument? document = null)
    {
        this.paths = paths;
        this.document = document;
        Reader = new FileViewer(paths, index, files, feedback, edit, open, Close, document).WithFeedbackId("FileViewerWindow.reader");
        Width = 1120;
        Height = 760;
        MinWidth = 640;
        MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowHeader.Configure(this);
        AutomationProperties.SetAutomationId(this, "viewer.window");
        WindowDecorationProperties.SetElementRole(Reader.TitleBar, WindowDecorationsElementRole.TitleBar);
        WindowDecorationProperties.SetElementRole(Reader.Commands, WindowDecorationsElementRole.User);
        var caption = WindowHeader.CaptionButtons(this, "Viewer");
        Grid.SetColumn(caption, 3);
        Reader.TitleBar.Children.Add(caption);
        Reader.ApplyTheme(themeId);
        SetCaption(Reader.DocumentCaption);
        Reader.CaptionChanged += SetCaption;
        AddHandler(KeyDownEvent, Reader.HandleDiffKey, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyUpEvent, Reader.ReleaseDiffKey, RoutingStrategies.Tunnel, handledEventsToo: true);
        Win32Properties.AddWndProcHookCallback(this, RestoreKeyboardFocus);
        Activated += (_, _) => Reader.RefreshAfterActivation();
        Deactivated += (_, _) => Reader.ResetKeys();
        Closed += (_, _) => Reader.Stop();
        Content = Reader;
        placement = new(this);
    }

    internal ViewerHandoff CaptureHandoff() => new(paths, Reader.CurrentIndex, WorkingDirectory, document, placement.Capture(), Reader.CaptureReadingState());
    internal void TrackPlacement() => placement.Track();

    internal void RestorePlacement(WindowPlacement saved)
    {
        WindowStartupLocation = WindowStartupLocation.Manual;
        TrackPlacement();
        placement.Restore(saved with
        {
            Active = false
        });
    }

    private nint RestoreKeyboardFocus(nint window, uint message, nint wParam, nint lParam, ref bool handled)
    {
        // Windows can send a key here while Avalonia still routes it to a different window.
        if (message is (KeyDownMessage or SystemKeyDownMessage) && IsActive && !IsKeyboardFocusWithin && !Reader.Commands.IsOpen)
        {
            Reader.ResetKeys();
            Reader.FocusReader();
        }
        return 0;
    }

    internal void FitInitialSize(Window owner)
    {
        var screen = owner.Screens.ScreenFromWindow(owner) ?? Screens.Primary;
        if (screen == null)
            return;
        Width = Math.Clamp(screen.WorkingArea.Width / screen.Scaling - 24, MinWidth, Width);
        Height = Math.Clamp(screen.WorkingArea.Height / screen.Scaling - 24, MinHeight, Height);
    }

    private void SetCaption(string caption) => Title = caption + " — Xcmd Viewer";
}
