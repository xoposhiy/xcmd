// @implements open-viewed-file, open-external-tool
namespace Xcmd.Desktop.Features.Viewer;

/// <summary>Programs outside the viewer that edit or open the current file.</summary>
public sealed record FileViewerActions(Func<string, Task> Edit, Func<string, Task> Open)
{
    public static FileViewerActions None { get; } = new(_ => Task.CompletedTask, _ => Task.CompletedTask);
}
