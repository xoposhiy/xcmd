// @implements open-viewers, quick-view-file, open-viewed-file
using Xcmd.Core.Reader;
using Xcmd.Desktop.Features.Feedback;

namespace Xcmd.Desktop.Features.Viewer.Reading;

/// <summary>The files that a viewer steps through, the current file and an optional document that the viewer shows instead of the file.</summary>
public sealed record ViewerFileList(string[] Paths, int Index, ViewerDocument? Document = null)
{
    /// <summary>A quick view starts without files and shows the file that the panel selects.</summary>
    public static ViewerFileList QuickView { get; } = new([], 0);
}

/// <summary>Services that all viewers of one workspace window share.</summary>
public sealed record ViewerServices(IViewerFiles Files, FeedbackController Feedback);
