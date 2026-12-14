// @implements open-viewers, quick-view-file, read-large-files, choose-view-mode
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Core.Reader;
using Xcmd.Desktop.Features.Feedback;
using Xcmd.Desktop.Features.Viewer.Diff;
using Xcmd.Desktop.Features.Viewer.Media;
using Xcmd.Desktop.Features.Viewer.Syntax;
using Xcmd.Infrastructure.Reader;
using Xcmd.Infrastructure.Syntax;
using Xcmd.Infrastructure.Text;

namespace Xcmd.Desktop.Features.Viewer.Reading;

public abstract partial class FileReaderControl : UserControl
{
    private protected readonly IViewerFiles files;
    private protected readonly FeedbackController feedback;
    private protected readonly string[] paths;
    private protected string? previewPath;
    private protected bool IsEmbedded => paths.Length == 0;
    private protected bool HasFile => !IsEmbedded || previewPath != null;
    internal event Action<string>? CaptionChanged;
    private protected readonly TextBlock information = new TextBlock() { FontSize = UiPalette.MetaSize, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(10, 4) }.WithFeedbackId("FileViewerWindow.information");
    private protected readonly TextBlock error = new TextBlock() { Foreground = UiPalette.Error, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(10, 4) }.WithFeedbackId("FileViewerWindow.error");
    private protected readonly TextBlock searchStatus = new TextBlock() { FontSize = UiPalette.MetaSize, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }.WithFeedbackId("FileViewerWindow.searchStatus");
    private protected readonly TextBlock readingStatus = new TextBlock() { Name = "ViewerReadingStatus", FontSize = UiPalette.MetaSize, Margin = new Thickness(8, 2), TextTrimming = TextTrimming.CharacterEllipsis }.WithFeedbackId("FileViewerWindow.readingStatus");
    private protected readonly TextBlock feedbackStatus = new TextBlock() { Name = "ViewerFeedbackStatus", FontSize = UiPalette.MetaSize, Margin = new Thickness(8, 2), TextTrimming = TextTrimming.CharacterEllipsis, IsVisible = false }.WithFeedbackId("FileViewerWindow.feedbackStatus");
    private protected readonly Image image = new Image() { Stretch = Stretch.Uniform }.WithFeedbackId("FileViewerWindow.image");
    private protected MenuItem previousPage = null!;
    private protected MenuItem nextPage = null!;
    private protected bool wrapLines = true;
    private protected EncodingChoice selectedEncoding = EncodingChoice.All[0];
    private protected FileSlice? slice;
    private protected ViewerEncoding detected = new(Encoding.UTF8, "UTF-8");
    private protected ViewerImage? decodedImage;
    private protected CancellationTokenSource? loading;
    private protected int index;
    private protected bool closed;
    private protected bool automaticMode = true;
    private protected bool imageCandidate;
    private protected bool binaryFile;
    private protected string? imageUnavailable;
    public FileViewMode Mode
    {
        get; private set;
    }
    public bool IsLoading
    {
        get; private set;
    }
    public bool IsArchiveReport
    {
        get; private set;
    }
    public bool IsSearching
    {
        get; private protected set;
    }
    public string CurrentPath => IsEmbedded ? previewPath ?? "" : paths[index];
    public string? Error => error.IsVisible ? error.Text : null;
    public long ByteOffset => slice?.Offset ?? 0;
    public long FileLength => structuredReader.Length ?? slice?.Length ?? 0;
    public string Information => information.Text ?? "";
    public bool HasImage => decodedImage != null;
    public string ReadingStatus => readingStatus.Text ?? "";
    public bool IsInformationVisible => information.IsVisible;
    public TextBlock Progress { get; } = new TextBlock() { Name = "ViewerProgress", MinWidth = 68, FontSize = UiPalette.MetaSize, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) }.WithFeedbackId("FileViewerWindow.Progress");
    private protected readonly TextBlock titlePath = new TextBlock() { FontSize = UiPalette.MetaSize, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(12, 0, 4, 0) }.WithFeedbackId("FileViewerWindow.titlePath");
    public long VisibleEnd
    {
        get; private protected set;
    }
    public double ViewedPercent => FileLength == 0 ? 100 : 100d * VisibleEnd / FileLength;
    public ScrollBar FileScroll { get; } = new ScrollBar() { Name = "ViewerFileScroll", Orientation = Orientation.Vertical, Width = 16 }.WithFeedbackId("FileViewerWindow.FileScroll");
    public SyntaxTextBox TextContent
    {
        get;
    } = new SyntaxTextBox()
    {
        Name = "ViewerContent",
        IsReadOnly = true,
        AcceptsReturn = true,
        IsUndoEnabled = false,
        FontFamily = new FontFamily("Consolas"),
        FontSize = UiPalette.BodySize,
        TextWrapping = TextWrapping.Wrap,
        Padding = new Thickness(10, 6),
        BorderThickness = new Thickness(0),
        Background = Brushes.Transparent
    }.WithFeedbackId("FileViewerWindow.TextContent");
    public TextBox Search { get; } = new TextBox() { Name = "ViewerSearch", PlaceholderText = "Find", MaxLength = 1024, Margin = new Thickness(0, 0, 12, 0) }.WithFeedbackId("FileViewerWindow.Search");
    private protected async void RunExternal(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowError(failure.Message);
        }
    }
    private protected void ShowError(string message)
    {
        error.Text = message;
        error.IsVisible = true;
    }
    internal void FocusReader()
    {
        if (!TextContent.IsVisible || !TextContent.Focus())
            Focus();
    }
    private protected sealed record EncodingChoice(string Label, int CodePage)
    {
        public static EncodingChoice[] All
        {
            get;
        } = [new("Auto", 0), new("UTF-8", 65001), new("UTF-16 LE", 1200), new("UTF-16 BE", 1201),
            new("UTF-32 LE", 12000), new("UTF-32 BE", 12001), new("Windows-1251", 1251), new("Windows-1252", 1252), new("DOS 866", 866), new("KOI8-R", 20866)];
    }

    private protected FileReaderControl(string[] paths, int index, IViewerFiles files, FeedbackController feedback, ViewerDocument? document)
    {
        this.paths = paths;
        this.index = index;
        this.files = files;
        this.feedback = feedback;
        this.document = document;
        structuredReader = new(files, TextContent, readingStatus, searchStatus, () => feedback.IsActive || Commands.IsOpen, RunExternal);
        structuredReader.ReadingPositionChanged += UpdateReadingPosition;
        structuredReader.IndexReady += SetStructuredMode;
        structuredReader.IndexFailed += ShowError;
    }

    private protected ViewerGitFile? gitFile;
    private protected ViewerDiffDisplay? diff;
    private protected int diffPageStart, diffPageLength;
    private protected int? diffNavigationPosition, diffMatchPosition;
    private protected string? syntaxLanguage;

    public abstract string SyntaxStatus
    {
        get;
    }
    private protected abstract void UpdateControls();
    private protected abstract void ClearSearch(bool focus = true);
    private protected abstract Task HighlightPageAsync(CancellationToken token);
    internal abstract void ApplyTheme(string? id);
    private protected abstract bool CanShowDiff(ViewerGitFile? file);
    private protected abstract void ResetGitView();
    private protected abstract void ClearDiff();
    private protected abstract void ClearDiffHint();
    private protected abstract Task RefreshGitAsync(bool wantDiff, bool reloadText, CancellationToken token);
    private protected abstract Task ReloadTextAsync(long anchor, CancellationToken token);
    private protected abstract Task<bool> TryShowDiffAsync(ViewerGitFile status, long anchor, CancellationToken token);
    private protected abstract void PlaceDiff(int position, int selection = 0, bool force = false, int? pageStart = null);
    private protected abstract void UpdateDiffReadingPosition();
    private protected abstract void MoveDiffViewport(double target);
    private protected abstract int DiffTop
    {
        get;
    }
    public Menu Commands { get; } = new Menu() { Name = "ViewerMenu", MinHeight = 24 }.WithFeedbackId("FileViewerWindow.Commands");
    private protected readonly SyntaxHighlighter highlighter = new();
    private protected ReaderTheme activeTheme = ReaderThemes.Default;
}
