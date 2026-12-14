// @implements reusable-file-viewer, open-viewers, quick-view-file, choose-view-mode, read-large-files, find-viewer-text, read-working-file-diff, report-control
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Xcmd.Core.Reader;
using Xcmd.Desktop.Features.Feedback;
using Xcmd.Desktop.Features.Viewer.Reading.Differences;

namespace Xcmd.Desktop.Features.Viewer;

public sealed partial class FileViewer : DiffReaderControl
{
    private readonly Func<string, Task> edit;
    private readonly Func<string, Task> open;
    private readonly Action close;
    private readonly ThemeVariantScope themeScope = new ThemeVariantScope().WithFeedbackId("FileViewer.themeScope");
    internal event Action? FileListFocusRequested;
    private readonly Border statusBar = new Border() { Name = "ViewerStatusBar", BorderThickness = new Thickness(0, 1, 0, 0) }.WithFeedbackId("FileViewerWindow.statusBar");
    private readonly Grid viewerBody = new Grid() { ColumnDefinitions = new ColumnDefinitions("*,Auto") }.WithFeedbackId("FileViewerWindow.viewerBody");
    private readonly Grid searchPanel = new Grid() { ColumnDefinitions = new ColumnDefinitions("Auto,260,*"), ColumnSpacing = 8, IsVisible = false, Margin = new Thickness(8, 4) }.WithFeedbackId("FileViewerWindow.searchPanel");
    private readonly Dictionary<FileViewMode, MenuItem> modeItems = [];
    private readonly Dictionary<int, MenuItem> encodingItems = [];
    private MenuItem wrapItem = null!;
    private MenuItem informationItem = null!;
    private MenuItem? previousFile;
    private MenuItem? nextFile;
    private bool updating;
    private IDisposable? feedbackNotice;
    public bool IsSearchVisible => searchPanel.IsVisible;
    public string SearchStatus => searchStatus.Text ?? "";
    public Grid TitleBar { get; } = new Grid() { Name = "ViewerTitleBar", Height = UiPalette.TitleHeight, ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Background = UiPalette.Canvas }.WithFeedbackId("FileViewerWindow.TitleBar");

    internal FileViewer(string[] paths, int index, IViewerFiles files, FeedbackController feedback,
        Func<string, Task> edit, Func<string, Task> open, Action close, ViewerDocument? document = null)
        : base(paths, index, files, feedback, document)
    {
        this.edit = edit;
        this.open = open;
        this.close = close;
        FeedbackTarget.SetContext(TextContent, () =>
        {
            var selected = TextContent.SelectedText ?? "";
            var length = Math.Min(4096, selected.Length);
            if (length < selected.Length && length > 0 && char.IsHighSurrogate(selected[length - 1]))
                length--;
            return new
            {
                selectedText = selected[..length],
                selectedLength = selected.Length,
                syntax = TextContent.Syntax?.Language?.Name ?? "Plain text"
            };
        });
        Focusable = true;
        Background = UiPalette.Canvas;
        ReaderShortcuts.BuildMenu(this);
        ConfigureFollowing();
        PreserveSelectionInMenus();
        ConfigureReaderAppearance();
        themeScope.Child = BuildContent();
        Content = themeScope;
        UpdateControls();
        AutomationProperties.SetAutomationId(TextContent, "viewer.content");
        AutomationProperties.SetAutomationId(information, "viewer.status");
        AutomationProperties.SetAutomationId(error, "viewer.error");
        AutomationProperties.SetAutomationId(Search, "viewer.search");
        AutomationProperties.SetAutomationId(searchStatus, "viewer.search-status");
        AutomationProperties.SetAutomationId(readingStatus, "viewer.reading-status");
        AutomationProperties.SetAutomationId(Progress, "viewer.progress");
        AutomationProperties.SetAutomationId(FileScroll, "viewer.file-scroll");
        if (IsEmbedded)
        {
            AddHandler(KeyDownEvent, HandleDiffKey, RoutingStrategies.Tunnel);
            AddHandler(KeyUpEvent, ReleaseDiffKey, RoutingStrategies.Tunnel, handledEventsToo: true);
        }
        AddHandler(KeyDownEvent, OnViewerKey, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnViewerKeyUp, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnSearchText, RoutingStrategies.Tunnel);
        AddHandler(PointerWheelChangedEvent, OnViewerWheel, RoutingStrategies.Tunnel);
        image.PointerPressed += (_, _) => FocusReader();
        TextContent.SizeChanged += (_, _) => UpdateReadingPosition();
        viewerBody.PointerMoved += UpdateDiffHint;
        viewerBody.PointerExited += (_, _) => ClearDiffHint();
        FileScroll.PropertyChanged += (_, e) => { if (e.Property == ScrollBar.ValueProperty && !updatingScroll && slice != null) SeekFromScrollBar((long)FileScroll.Value); };
        Search.TextChanging += (_, _) => SearchChanged();
    }

    private Grid BuildContent()
    {
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,Auto,Auto") }.WithFeedbackId("FileViewerWindow.layout");
        layout.Children.Add(BuildTitleBar());
        ScrollViewer.SetHorizontalScrollBarVisibility(TextContent, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(TextContent, ScrollBarVisibility.Hidden);
        diffOverlay.IsVisible = false;
        viewerBody.Children.Add(diffOverlay);
        viewerBody.Children.Add(TextContent);
        viewerBody.Children.Add(structuredReader.Highlight);
        viewerBody.Children.Add(image);
        Grid.SetColumn(FileScroll, 1);
        viewerBody.Children.Add(FileScroll);
        Grid.SetRow(viewerBody, 1);
        layout.Children.Add(viewerBody);
        if (IsEmbedded)
        {
            searchPanel.ColumnDefinitions = new ColumnDefinitions("Auto,*");
            searchPanel.RowDefinitions = new RowDefinitions("Auto,Auto");
        }
        searchPanel.Children.Add(new TextBlock { Text = "Find", VerticalAlignment = VerticalAlignment.Center }.WithFeedbackId("FileViewerWindow.BuildContent"));
        Grid.SetColumn(Search, 1);
        searchPanel.Children.Add(Search);
        if (IsEmbedded)
        {
            Grid.SetRow(searchStatus, 1);
            Grid.SetColumnSpan(searchStatus, 2);
        }
        else
            Grid.SetColumn(searchStatus, 2);
        searchPanel.Children.Add(searchStatus);
        Grid.SetRow(searchPanel, 2);
        layout.Children.Add(searchPanel);
        Grid.SetRow(error, 3);
        layout.Children.Add(error);
        Grid.SetRow(information, 4);
        layout.Children.Add(information);
        statusBar.Child = BuildStatusBar();
        Grid.SetRow(statusBar, 5);
        layout.Children.Add(statusBar);
        return layout;
    }

    internal void Stop()
    {
        closed = true;
        IsFollowing = false;
        followTimer.Stop();
        feedbackNotice?.Dispose();
        ClearDiffHint();
        loading?.Cancel();
        searching?.Cancel();
        structuredReader.Reset();
        ReleaseImage();
    }

    internal void SetFeedbackHint(string text)
    {
        feedbackNotice?.Dispose();
        feedbackNotice = null;
        feedbackStatus.Text = text;
        feedbackStatus.IsVisible = text.Length > 0;
        readingStatus.IsVisible = text.Length == 0;
    }

    internal void ShowFeedbackSaved()
    {
        SetFeedbackHint("Comment saved.");
        feedbackNotice = Avalonia.Threading.DispatcherTimer.RunOnce(() =>
        {
            feedbackNotice = null;
            if (!closed && !feedback.IsActive)
                SetFeedbackHint("");
        }, TimeSpan.FromSeconds(3));
    }
}
