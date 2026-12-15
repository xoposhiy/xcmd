// @implements choose-view-mode, read-large-files, find-viewer-text, highlight-source
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Xcmd.Core.Reader;
using Xcmd.Core.StructuredJson;
using Xcmd.Desktop.Features.Viewer.Syntax;
using Xcmd.Infrastructure.StructuredJson;

namespace Xcmd.Desktop.Features.Viewer.Structured;

internal sealed partial class StructuredJsonReader
{
    internal static string ShortcutHelp => string.Join("\n", Keys.Entries.Select(e => $"{e.Keys}: {e.Description}"));

    private readonly SyntaxTextBox textContent;
    private readonly IViewerFiles files;
    private readonly TextBlock readingStatus;
    private readonly TextBlock searchStatus;
    private readonly StructuredJsonHighlight highlight = new StructuredJsonHighlight().WithFeedbackId("FileViewer.structuredHighlight");
    private readonly Func<bool> inputBlocked;
    private readonly Action<Func<Task>> runExternal;
    private StructuredJsonSource? structured;
    private StructuredJsonPage? structuredPage;
    private StructuredJsonFolds structuredFolds = StructuredJsonFolds.Initial;
    private StructuredCursor structuredCursor;
    private LocalCursor structuredProjection;
    private ScrollViewer? textScroll;
    private TextPresenter? presenter;
    private bool placingStructured;
    private bool structuredCuePending;
    private string? structuredNotice;
    private string accent = ReaderThemes.Default.Accent;
    private string encodingName = "";
    private CancellationTokenSource? structuredCommand;

    public bool IsActive => structured != null;
    public long? Length => structured?.Bytes.Length;
    public Control Highlight => highlight;
    public event Action? ReadingPositionChanged;
    public event Action? IndexReady;
    public event Action<string>? IndexFailed;
    private readonly record struct StructuredCursor(int Caret, int Start, int End, int Element)
    {
        public static StructuredCursor At(int caret, int element) => new(caret, caret, caret, element);
    }
    private readonly record struct LocalCursor(int Caret, int Start, int End);

    /// <summary>The reader controls that the structured view shares with the file reader.</summary>
    internal sealed record SharedControls(SyntaxTextBox Text, TextBlock ReadingStatus, TextBlock SearchStatus);

    public StructuredJsonReader(IViewerFiles files, SharedControls controls, Func<bool> inputBlocked, Action<Func<Task>> runExternal)
    {
        this.files = files;
        textContent = controls.Text;
        readingStatus = controls.ReadingStatus;
        searchStatus = controls.SearchStatus;
        this.inputBlocked = inputBlocked;
        this.runExternal = runExternal;
        textContent.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent, ClickStructuredFold, RoutingStrategies.Tunnel);
        textContent.PropertyChanged += OnTextPropertyChanged;
    }

    private void OnTextPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (!IsActive || placingStructured)
            return;
        if (change.Property != TextBox.CaretIndexProperty && change.Property != TextBox.SelectionStartProperty &&
            change.Property != TextBox.SelectionEndProperty)
            return;
        CancelStructuredCommand();
        if (structuredCuePending)
            return;
        structuredCuePending = true;
        Dispatcher.UIThread.Post(() =>
        {
            structuredCuePending = false;
            if (!IsActive)
                return;
            CaptureStructuredCursor();
            UpdateStructuredCue();
        }, DispatcherPriority.Input);
    }

    public void Reset()
    {
        CancelStructuredCommand();
        structured = null;
        structuredPage = null;
        structuredFolds = StructuredJsonFolds.Initial;
        structuredMatch = null;
        structuredNotice = null;
        highlight.IsVisible = false;
    }

    public void AttachViewport(ScrollViewer? scroll, TextPresenter? textPresenter)
    {
        textScroll = scroll;
        presenter = textPresenter;
    }

    public async Task OpenAsync(string path, Encoding encoding, ByteCursor cursor, CancellationToken token)
    {
        StructuredJsonSource source;
        try
        {
            source = await Task.Run(() => StructuredJsonSource.ReadAsync(files, path, encoding, token), token);
        }
        catch (Exception failure) when (failure is FormatException or ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            token.ThrowIfCancellationRequested();
            IndexFailed?.Invoke("Could not open Structured view. " + failure.Message);
            return;
        }
        token.ThrowIfCancellationRequested();
        encodingName = encoding.WebName;
        IndexReady?.Invoke();
        Enter(source, cursor);
    }

    public async Task<bool> HasChangedAsync(string path, CancellationToken token)
    {
        var version = await Task.Run(() => files.VersionAsync(path, token), token);
        token.ThrowIfCancellationRequested();
        return version != structured?.Version;
    }

    private void Enter(StructuredJsonSource source, ByteCursor cursor)
    {
        structured = source;
        var position = source.Bytes.CharacterAt(cursor.Caret);
        var selectionStart = source.Bytes.CharacterAt(cursor.Start);
        var selectionEnd = source.Bytes.CharacterAt(cursor.End);
        var element = source.Tree.ElementAt(position);
        structuredFolds = StructuredJsonFolds.Initial.Reveal(source.Tree, element)
            .Reveal(source.Tree, source.Tree.ElementAt(selectionStart)).Reveal(source.Tree, source.Tree.ElementAt(selectionEnd));
        PlaceStructured(new(position, selectionStart, selectionEnd, element), position, 0);
    }

    public ByteCursor CapturePosition()
    {
        var source = structured!;
        var cursor = CaptureStructuredCursor();
        return new(source.Bytes.At(cursor.Caret), source.Bytes.At(cursor.Start), source.Bytes.At(cursor.End));
    }

    public void ApplyAccent(string color)
    {
        accent = color;
        UpdateStructuredCue();
    }

    private void UpdateStructuredCue()
    {
        if (structured is not { } source || structuredPage is not { } page)
            return;
        var id = structuredCursor.Element;
        var element = source.Tree[id];
        var siblings = element.Parent < 0 ? "Root" :
            $"{(element.Member == null ? "Item" : "Field")} {element.Index + 1:N0} of {source.Tree[element.Parent].Children.Count:N0}";
        var groupText = DescribePeerGroups(source.Tree, id);
        var groupStatus = structuredNotice == null ? groupText : $"{structuredNotice} · {groupText}";
        readingStatus.Text = $"Structured · {source.Tree.Path(id)} · {siblings} · {encodingName}\n{groupStatus}";
        ToolTip.SetTip(readingStatus, readingStatus.Text + "\n\n" + ShortcutHelp);

        var line = page.LineAt(textContent.CaretIndex);
        var inPage = structuredCursor.Caret >= page.Start && structuredCursor.Caret <= page.End;
        var start = line.Row.Element == id ? Math.Max(line.Start, page.ToDisplay(line.SourceStart)) : page.ToDisplay(element.Start);
        var end = line.Row.Element == id ? line.End : Math.Min(line.End, page.ToDisplay(element.End, trailing: true));
        highlight.Update(inPage ? presenter : null, start, end - start, Brush.Parse(accent));
    }

    private static string DescribePeerGroups(StructuredJsonTree tree, int id)
    {
        var navigation = tree.PeerGroup(id, includeObjectRecords: true);
        if (navigation == null)
            return "Group commands unavailable";
        var path = tree.Path(id, navigation.Item);
        if (tree[navigation.Container].Kind == JsonElementKind.Array)
            return $"Group: {path}";
        var layout = tree.PeerGroup(id);
        var description = $"Navigation group: {path}";
        return layout == null ? description : $"{description} · Layout group: {tree.Path(id, layout.Item)}";
    }
}
