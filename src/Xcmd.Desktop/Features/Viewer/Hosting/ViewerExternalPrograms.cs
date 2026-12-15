// @implements open-viewed-file, open-external-tool, compare-panel-files
using Xcmd.Core.Commands;

namespace Xcmd.Desktop.Features.Viewer.Hosting;

/// <summary>External programs that edit, open and compare the files that viewers show.</summary>
internal sealed record ViewerExternalPrograms(string? EditorPath, string? ComparisonExecutable,
    Func<ExternalLaunch, Task> Launch, Func<string, string, Task> OpenFile);
