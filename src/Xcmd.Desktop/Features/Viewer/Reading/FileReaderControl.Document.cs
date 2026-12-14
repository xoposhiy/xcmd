// @implements open-viewers, quick-view-file, open-viewed-file, browse-snapshot

using Xcmd.Core.Reader;

namespace Xcmd.Desktop.Features.Viewer.Reading;

public abstract partial class FileReaderControl
{
    private protected readonly ViewerDocument? document;
    public bool IsDocumentReadOnly => document?.IsReadOnly == true;
    public string DocumentCaption => document?.Caption ?? CurrentPath;

    private protected bool AllowExternalAction()
    {
        if (!IsDocumentReadOnly)
            return true;
        ShowError("This Git view is read-only. Open the working file in a regular folder to edit it.");
        return false;
    }

    private protected void UpdateDocumentTitle()
    {
        titlePath.Text = !HasFile ? "Quick view" : document?.Caption ?? Path.GetFileName(CurrentPath);
        if (IsArchiveReport)
            titlePath.Text += " · Archive contents";
        CaptionChanged?.Invoke(DocumentCaption + (IsArchiveReport ? " — Archive contents" : ""));
        var tip = IsEmbedded ? $"{ReaderKeys.QuickViewFocus.Keys} switches focus between the viewer and the file list." : "";
        Avalonia.Controls.ToolTip.SetTip(titlePath, HasFile ? (IsEmbedded ? DocumentCaption + "\n" + tip : DocumentCaption) : tip);
    }
}
