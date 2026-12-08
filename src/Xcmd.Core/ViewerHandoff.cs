// @implements restore-workspace, release-handoff, open-viewers, inspect-agent-session
namespace Xcmd.Core;

public sealed record InspectorHandoff(AgentSession Session, WindowPlacement Window, InspectorRange? Range)
{
    public bool ActivityView { get; init; }
    public string? ActivityAgent { get; init; }
    public string[]? ActivityRows { get; init; }
}
public sealed record InspectorRange(long From, long To, long ZoomFrom, long ZoomTo, bool Zoomed, string? Agent,
    [property: System.Text.Json.Serialization.JsonPropertyName("Tokens")] bool CostAxis)
{
    public int? FirstResponse { get; init; }
    public int? LastResponse { get; init; }
    public int? ZoomFirstResponse { get; init; }
    public int? ZoomLastResponse { get; init; }
}

public sealed record ViewerHandoff(string[] Paths, int Index, string WorkingDirectory, ViewerDocument? Document,
    WindowPlacement Window, ViewerReadingState Reading);

public sealed record ViewerReadingState(FileViewMode? Mode, long FirstByte, double ScrollX, int CodePage,
    bool Wrap, bool Diff, bool Follow, bool InformationVisible)
{
    public int? DiffPosition { get; init; }
}
