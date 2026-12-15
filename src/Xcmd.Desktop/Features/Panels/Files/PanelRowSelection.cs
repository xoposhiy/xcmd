// @implements mark-entries, refresh-entries
namespace Xcmd.Desktop.Features.Panels.Files;

/// <summary>The marked names and the current row name to restore after the panel rows change.</summary>
internal readonly record struct PanelRowSelection(string[] SelectedNames, string? CurrentName);
