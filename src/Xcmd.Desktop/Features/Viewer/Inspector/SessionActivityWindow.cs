// @implements agent-session-overview, open-viewers
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Desktop.Features.Feedback;

namespace Xcmd.Desktop.Features.Viewer.Inspector;

using Xcmd.Core.Browsing;
using Xcmd.Core.Reader;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Features.Viewer.Inspector.Activity;
using Xcmd.Desktop.Features.Viewer.Inspector.Files;
using Xcmd.Infrastructure.SessionInspection;
using static Xcmd.Desktop.Features.Viewer.Inspector.Presentation.InspectorStyle;

internal sealed record SessionActivityWindowOptions
{
    public required AgentSession Session
    {
        get; init;
    }
    public required IAgentSessions Source
    {
        get; init;
    }
    public required FeedbackController Feedback
    {
        get; init;
    }
    public required Action<string, SessionFileCommand> UseFile
    {
        get; init;
    }
    public required FileTypes FileTypes
    {
        get; init;
    }
}

internal sealed class SessionActivityWindow : Window
{
    internal static readonly ShortcutHelp RefreshHelp = new(ShortcutCategory.Sessions, "F5", "Refresh the session inspector");

    private readonly AgentSession session;
    private readonly IAgentSessions source;
    private readonly FeedbackController feedback;
    private readonly Action<string, SessionFileCommand> useFile;
    private readonly FileIconCache icons;
    private FileTypes fileTypes;
    private readonly WorkspaceWindowPlacement placement;
    private readonly Button refresh;
    private readonly CancellationTokenSource lifetime = new();
    private readonly ContentControl body = new ContentControl
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch
    }.WithFeedbackId("SessionActivity.body");
    private InspectorHandoff? restored;

    internal SessionActivityWindow(SessionActivityWindowOptions options)
    {
        session = options.Session;
        source = options.Source;
        feedback = options.Feedback;
        useFile = options.UseFile;
        fileTypes = options.FileTypes;
        icons = new(this);
        placement = new(this);
        Title = session.DisplayTopic + " — Session Inspector";
        Width = 1140;
        Height = 800;
        MinWidth = 480;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowHeader.Configure(this);
        AutomationProperties.SetName(this, "Session Inspector");

        refresh = RefreshButton();
        var layout = Grid("SessionActivity.window", "*", "Auto,*");
        Put(layout, TitleBar());
        Put(layout, body, 0, 1);
        Content = layout;

        Opened += async (_, _) => await LoadAsync();
        Closed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); icons.Dispose(); };
        AddHandler(KeyDownEvent, RefreshOnF5, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, ClearOrCloseOnEscape, RoutingStrategies.Bubble);
    }

    private Grid TitleBar()
    {
        var header = Grid("SessionActivity.titleBar", "*,Auto,Auto");
        header.Height = 40;
        header.Background = UiPalette.Surface;
        WindowDecorationProperties.SetElementRole(header, WindowDecorationsElementRole.TitleBar);
        var title = Text("SessionActivity.title", session.ProjectName + "   /   " + session.DisplayTopic, 16).Strong();
        title.Margin = new Thickness(16, 0);
        ToolTip.SetTip(title, Title);
        Put(header, title);
        Put(header, refresh, 1);
        Put(header, WindowHeader.CaptionButtons(this, "SessionActivity"), 2);
        return header;
    }

    private Button RefreshButton()
    {
        var button = Action("SessionActivity.refresh", "↻", () => _ = LoadAsync(), "Refresh session (F5)");
        button.FontSize = 19;
        button.Classes.Add("quiet");
        AutomationProperties.SetName(button, "Refresh session");
        WindowDecorationProperties.SetElementRole(button, WindowDecorationsElementRole.User);
        return button;
    }

    private void RefreshOnF5(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.F5 || e.KeyModifiers != KeyModifiers.None || feedback.IsPickingIn(this))
            return;
        e.Handled = true;
        _ = LoadAsync();
    }

    private void ClearOrCloseOnEscape(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || feedback.IsPickingIn(this))
            return;
        e.Handled = true;
        if (body.Content is not SessionActivityPage page || !page.ClearSelection())
            Close();
    }

    internal void SetFileTypes(FileTypes types)
    {
        fileTypes = types;
        if (body.Content is SessionActivityPage page)
            page.SetFileTypes(types);
    }

    internal InspectorHandoff Capture()
    {
        var page = body.Content as SessionActivityPage;
        return new(session, placement.Capture())
        {
            ActivityAgent = page?.Agent ?? restored?.ActivityAgent,
            ActivityRows = page?.SelectionKeys ?? restored?.ActivityRows
        };
    }

    internal void OpenFor(Window owner, InspectorHandoff? saved)
    {
        if (saved == null && owner.Screens.ScreenFromWindow(owner) is { } screen)
        {
            var area = screen.WorkingArea;
            Width = Math.Clamp(area.Width / screen.Scaling - 24, MinWidth, Width);
            Height = Math.Clamp(area.Height / screen.Scaling - 24, MinHeight, Height);
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(area.X + (int)((area.Width - Width * screen.Scaling) / 2),
                area.Y + (int)((area.Height - Height * screen.Scaling) / 2));
        }
        placement.Track();
        restored = saved;
        if (saved != null)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            placement.Restore(saved.Window with
            {
                Active = false
            });
            ShowActivated = false;
        }
        else
            WindowState = WindowState.Maximized;
        Show();
    }

    private async Task LoadAsync()
    {
        if (!refresh.IsEnabled)
            return;
        var token = lifetime.Token;
        refresh.IsEnabled = false;
        if (body.Content is not SessionActivityPage)
            SetStatus("Reading session…");
        try
        {
            var report = await source.ReadActivityAsync(session, token);
            if (!token.IsCancellationRequested)
                await ShowReportAsync(report, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (!token.IsCancellationRequested)
                ShowReadFailure(error.Message);
        }
        finally { if (!token.IsCancellationRequested) refresh.IsEnabled = true; }
    }

    private async Task ShowReportAsync(SessionActivityReport report, CancellationToken token)
    {
        var prior = body.Content as SessionActivityPage;
        if (prior != null)
            restored = Capture();
        var page = new SessionActivityPage(report, ShowCall, new SessionFileServices(session, useFile, fileTypes, icons), restored)
            .WithFeedbackId("SessionActivity.overview");
        if (prior != null)
            page.DetailTab = prior.DetailTab;
        body.Content = page;
        if (IsActive)
            page.FocusTimeline();
        var ignored = await Task.Run(() => SessionActivityLocalFiles.ReadIgnoredAsync(session, report, token), token);
        if (!token.IsCancellationRequested)
            page.SetIgnoredFiles(ignored);
    }

    private void ShowReadFailure(string message)
    {
        if (body.Content is SessionActivityPage)
            restored = Capture();
        SetStatus("Cannot read this session", message);
    }

    private void SetStatus(string heading, string? error = null)
    {
        var box = Stack("SessionActivity.status", 10);
        box.Margin = UiPalette.FormMargin;
        box.Children.Add(Text("SessionActivity.statusTitle", heading, 20).Strong());
        if (error != null)
        {
            var message = Text("SessionActivity.error", error, 14, UiPalette.Secondary);
            message.TextWrapping = TextWrapping.Wrap;
            message.TextTrimming = TextTrimming.None;
            box.Children.Add(message);
            box.Children.Add(Action("SessionActivity.retry", "Read again", () => _ = LoadAsync()));
        }
        body.Content = box;
    }

    private async void ShowCall(TraceCall call, ResponseUsage? usage, Control details)
    {
        var prior = FocusManager?.GetFocusedElement() as Control;
        var dialog = new ToolCallDialog(call, usage, details).WithFeedbackId("SessionActivity.toolCallDialog");
        dialog.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape || feedback.IsPickingIn(dialog))
                return;
            e.Handled = true;
            dialog.Close();
        }, RoutingStrategies.Bubble);
        feedback.Attach(dialog);
        await dialog.ShowDialog(this);
        prior?.Focus();
    }
}
