// @implements open-viewers, choose-view-mode, read-large-files, find-viewer-text, highlight-source, follow-log, open-viewed-file, inspect-archives, read-working-file-diff
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Xcmd.Core.Browsing;
using Xcmd.Core.Reader;
using Xcmd.Desktop.Features.Viewer.Reading;
using Xcmd.Desktop.Features.Viewer.Structured;

namespace Xcmd.Desktop.Features.Viewer;

public sealed partial class FileViewer
{
    private protected override void UpdateControls()
    {
        UpdateModeItems();
        UpdateEncodingItems();
        UpdateSyntaxControls();
        var text = Mode != FileViewMode.Image;
        UpdateTextItems(text);
        if (diff == null && !structuredReader.IsActive)
        {
            previousPage.IsEnabled = text && FirstVisibleByte > 0;
            nextPage.IsEnabled = text && VisibleEnd < FileLength;
        }
        UpdateDiffCommands();
        if (previousFile != null)
        {
            previousFile.IsEnabled = index > 0;
            previousFile.InputGesture = !structuredReader.IsActive ? ReaderKeys.PreviousFileKey.Gesture : null;
        }
        if (nextFile != null)
        {
            nextFile.IsEnabled = index + 1 < paths.Length;
            nextFile.InputGesture = !structuredReader.IsActive ? ReaderKeys.NextFileKey.Gesture : null;
        }
        UpdateWrapping();
    }

    private void UpdateModeItems()
    {
        foreach (var pair in modeItems)
        {
            pair.Value.IsChecked = pair.Key == Mode;
            pair.Value.IsEnabled = slice != null && (!IsArchiveReport || pair.Key == FileViewMode.Text);
            ToolTip.SetTip(pair.Value, IsArchiveReport ? "This view shows an archive report." : null);
        }
        var specialized = SpecializedMode;
        specializedModeItem.IsChecked = Mode is FileViewMode.Image or FileViewMode.Structured;
        specializedModeItem.IsEnabled = specialized.HasValue;
        ToolTip.SetTip(specializedModeItem, specialized switch
        {
            FileViewMode.Image => "Show the image.",
            FileViewMode.Structured => "Show structured JSON.\n\n" + StructuredJsonReader.ShortcutHelp,
            _ => imageUnavailable ?? "No specialized view is available for this file."
        });
    }

    private void UpdateEncodingItems()
    {
        var enabled = Mode == FileViewMode.Text && slice != null && !IsArchiveReport;
        foreach (var pair in encodingItems)
        {
            pair.Value.IsChecked = pair.Key == selectedEncoding.CodePage;
            pair.Value.IsEnabled = enabled;
        }
    }

    private void UpdateTextItems(bool text)
    {
        foreach (var item in textCommands)
            item.IsEnabled = text && slice != null;
        TextContent.IsVisible = text;
        image.IsVisible = !text;
        FileScroll.IsVisible = text;
        wrapItem.IsEnabled = Mode == FileViewMode.Text && slice != null;
        wrapItem.IsChecked = wrapLines;
        informationItem.IsChecked = information.IsVisible;
        followItem.IsEnabled = slice != null && text && !structuredReader.IsActive && diff == null && !IsArchiveReport && !IsDocumentReadOnly && !ArchivePath.IsEntry(CurrentPath);
        Search.IsEnabled = text && slice != null;
        UpdateExternalItems();
    }

    private void UpdateWrapping()
    {
        var wrap = Mode == FileViewMode.Text && wrapLines;
        TextContent.TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
        ScrollViewer.SetHorizontalScrollBarVisibility(TextContent, wrap ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto);
    }
}
