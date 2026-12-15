// @implements workspace-storage, recent-locations
using System.Text.Json.Serialization;

namespace Xcmd.Core.Browsing;

public sealed record PanelState(string DirectoryPath, SortOrder Sort, string? Cursor, string[] Selected,
    Dictionary<string, string> Cursors, ColumnState[] Columns, double ScrollX, double ScrollY, DirectoryMeasurement[]? Sizes = null, bool HasMarks = false, SearchPanelState? SearchResults = null, string[]? DriveDirectories = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? History
    {
        get; init;
    }
}
public sealed record SearchPanelState(string Root, FileSearchResult[] Results, string? Cursor, string[] Selected, bool HasMarks, SortOrder Sort, double ScrollX, double ScrollY);
public sealed record ColumnState(double Width, bool Star);
