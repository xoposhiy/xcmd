// @implements open-search-match, find-viewer-text, read-working-file-diff
using Avalonia.Input;
using Xcmd.Core.Reader;
using Xcmd.Infrastructure.Commands;
using Xcmd.Infrastructure.Text;

namespace Xcmd.Desktop.Features.Viewer;

public sealed partial class FileViewer
{
    public string RememberedSearch { get; set; } = "";
    public event Action<string>? SearchTextChanged;

    public async Task SearchFromResultsAsync(string text, int? codePage)
    {
        if (closed || slice == null || text.Length == 0)
            return;
        if (codePage is > 0)
        {
            selectedEncoding = EncodingChoice.All.FirstOrDefault(choice => choice.CodePage == codePage)
                ?? new EncodingChoice("Search encoding", codePage.Value);
            await RunAsync(token => ChangeModeAsync(FileViewMode.Text, token));
        }
        updating = true;
        Search.Text = text;
        updating = false;
        RememberSearch(text);
        searchPanel.IsVisible = true;
        await SearchAsync(0);
    }

    private CancellationTokenSource? searching;
    private FileTextMatch? match;
    private bool altSearchArmed;
    private bool suppressSearchText;
    private string altSearchText = "";

    internal static partial class ReaderShortcuts
    {
        private static bool HandleSearchStart(FileViewer reader, KeyEventArgs e)
        {
            if (e.Key is Key.LeftAlt or Key.RightAlt)
            {
                reader.altSearchArmed = true;
                return true;
            }
            reader.suppressSearchText = false;
            if ((!reader.altSearchArmed && !e.KeyModifiers.HasFlag(KeyModifiers.Alt)) || e.KeyModifiers.HasFlag(KeyModifiers.Control) || reader.Mode == FileViewMode.Image || reader.slice == null)
                return false;
            var stroke = KeyboardLayouts.FromPhysicalSymbol(e.PhysicalKey.ToQwertyKeySymbol(false), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            var text = !string.IsNullOrEmpty(e.KeySymbol) ? e.KeySymbol : stroke?.Fallback ?? e.Key.ToString().ToLowerInvariant();
            if (text.Length != 1 || !char.IsLetter(text[0]))
                return false;
            if (!reader.IsSearchVisible)
                reader.FocusSearch();
            reader.Search.Focus();
            reader.Search.SelectedText = text;
            reader.altSearchText = text;
            reader.suppressSearchText = true;
            return true;
        }

        private static ViewerCommand[] SearchCommands() =>
        [
            new(new("Ctrl+F"), "Find", "find", "Search", ViewerScope.Search, v => v.FocusSearch(), ShortcutCategory.FindText, TextOnly: true),
            new(new("F3"), "Next match", "find-next", "Search", ViewerScope.Search, v => v.FindMatch(1), ShortcutCategory.FindText, TextOnly: true),
            new(new("Shift+F3"), "Previous match", "find-previous", "Search", ViewerScope.Search, v => v.FindMatch(-1), ShortcutCategory.FindText, TextOnly: true),
            new(new("Tab"), "Next match while searching", "tab-next", null, ViewerScope.Search, v => v.FindMatch(1), ShortcutCategory.FindText, When: v => !string.IsNullOrEmpty(v.Search.Text)),
            new(new("Shift+Tab"), "Previous match while searching", "tab-previous", null, ViewerScope.Search, v => v.FindMatch(-1), ShortcutCategory.FindText, When: v => !string.IsNullOrEmpty(v.Search.Text)),
            new(new("Enter"), "Find the next match from the search field", "enter-next", null, ViewerScope.Search, v => v.FindMatch(1), ShortcutCategory.FindText, When: v => v.Search.IsKeyboardFocusWithin),
            new(new("Shift+Enter"), "Find the previous match from the search field", "enter-previous", null, ViewerScope.Search, v => v.FindMatch(-1), ShortcutCategory.FindText, When: v => v.Search.IsKeyboardFocusWithin)
        ];
    }

    private void FindMatch(int direction)
    {
        if (string.IsNullOrEmpty(Search.Text))
            FocusSearch();
        RunExternal(() => SearchAsync(direction));
    }

    private void SearchChanged()
    {
        PauseFollowing();
        match = null;
        diffMatchPosition = null;
        if (updating)
            return;
        if (string.IsNullOrEmpty(Search.Text))
        {
            searching?.Cancel();
            structuredReader.ClearSearch();
            searchStatus.Text = "";
            return;
        }
        RememberSearch(Search.Text);
        _ = SearchAsync(0);
    }

    private void RememberSearch(string text)
    {
        if (text.Length > 0)
        {
            RememberedSearch = text;
            SearchTextChanged?.Invoke(text);
        }
    }

    private protected override void ClearSearch(bool focus = true)
    {
        altSearchArmed = false;
        suppressSearchText = false;
        searching?.Cancel();
        match = null;
        diffMatchPosition = null;
        structuredReader.ClearSearch();
        updating = true;
        Search.Text = "";
        updating = false;
        searchStatus.Text = "";
        searchPanel.IsVisible = false;
        if (focus)
            FocusReader();
    }

    private void FocusSearch()
    {
        if (Mode == FileViewMode.Image || slice == null)
            return;
        if (string.IsNullOrEmpty(Search.Text) && RememberedSearch.Length > 0)
        {
            updating = true;
            Search.Text = RememberedSearch;
            updating = false;
        }
        searchPanel.IsVisible = true;
        Search.Focus();
        Search.SelectAll();
    }

    private void OnSearchText(object? sender, TextInputEventArgs e)
    {
        if (feedback.IsActive || Commands.IsOpen || string.IsNullOrEmpty(e.Text))
            return;
        if (suppressSearchText && string.Equals(e.Text, altSearchText, StringComparison.Ordinal))
        {
            suppressSearchText = false;
            e.Handled = true;
            return;
        }
        if (!Search.IsKeyboardFocusWithin)
            e.Handled = true;
    }

    private async Task SearchAsync(int direction)
    {
        if (Mode == FileViewMode.Image || slice == null)
            return;
        if (string.IsNullOrEmpty(Search.Text))
        {
            FocusSearch();
            return;
        }
        if (diff != null)
        {
            SearchDiff(direction, Search.Text);
            return;
        }
        await SearchReaderAsync(direction);
    }

    private async Task SearchReaderAsync(int direction)
    {
        searching?.Cancel();
        loading?.Cancel();
        using var request = new CancellationTokenSource();
        searching = request;
        IsSearching = true;
        searchStatus.Text = "Searching…";
        var searchStructured = structuredReader.IsActive;
        var codePage = SearchCodePage();
        var start = SearchStart(direction);
        try
        {
            if (direction == 0)
                await Task.Delay(100, request.Token);
            if (searchStructured)
                await structuredReader.FindAsync(Search.Text!, direction, request.Token);
            else
                await FindInFileAsync(new(CurrentPath, Search.Text!, codePage, start, direction < 0), request.Token);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if (!closed && searching == request)
                searchStatus.Text = "Search failed: " + failure.Message;
        }
        finally { if (searching == request) { searching = null; IsSearching = false; } }
    }

    private int SearchCodePage()
    {
        if (Mode != FileViewMode.Text)
            return 28591;
        return selectedEncoding is { CodePage: > 0 } choice ? choice.CodePage : detected.Encoding.CodePage;
    }

    private long SearchStart(int direction)
    {
        if (direction == 0)
            return 0;
        if (match == null)
            return ByteOffset;
        return direction < 0 ? match.Offset : match.Offset + match.Length;
    }

    private async Task FindInFileAsync(FileTextQuery query, CancellationToken token)
    {
        var found = await files.FindAsync(query, token);
        token.ThrowIfCancellationRequested();
        match = found;
        if (found == null)
        {
            searchStatus.Text = "No matches in this file";
            return;
        }

        var offset = found.Offset / FileSlice.PageSize * FileSlice.PageSize;
        if (found.Offset + found.Length > offset + FileSlice.PageSize)
            offset = found.Offset;
        await LoadPageAsync(offset, token);
        token.ThrowIfCancellationRequested();
        SelectMatch(found);
        searchStatus.Text = $"Match at byte {found.Offset:N0}{(found.Wrapped ? " · Wrapped" : "")}";
    }

    private void SelectMatch(FileTextMatch found)
    {
        if (slice == null)
            return;
        var start = (int)(found.Offset - slice.Offset);
        var (position, length) = Mode == FileViewMode.Text
            ? TextSelection(slice, start, found)
            : ByteSelection(slice.Offset, start, found.Length);
        TextContent.CaretIndex = position + length;
        TextContent.SelectionStart = position;
        TextContent.SelectionEnd = position + length;
        TextContent.UpdateLayout();
        UpdateReadingPosition();
    }

    private (int Position, int Length) TextSelection(FileSlice page, int start, FileTextMatch found)
    {
        var encoding = selectedEncoding is { CodePage: > 0 } choice ? ViewerText.GetEncoding(choice.CodePage) : detected.Encoding;
        var prefix = new FileSlice(page.Offset, found.Offset, page.Bytes[..start]);
        return (ViewerText.Decode(prefix, encoding).Length, encoding.GetCharCount(page.Bytes, start, found.Length));
    }

    private (int Position, int Length) ByteSelection(long offset, int start, int length)
    {
        var hex = Mode == FileViewMode.Hex;
        var width = hex ? 16 : 64;
        var row = start / width * width;
        var label = (offset + row).ToString("X8");
        var line = (TextContent.Text ?? "").IndexOf(label + "  ", StringComparison.Ordinal);
        var column = start % width;
        var firstByte = line + label.Length + 2;
        if (!hex)
            return (firstByte + column, Math.Min(length, width - column));
        return (firstByte + column * 3 + (column >= 8 ? 1 : 0), 2);
    }
}
