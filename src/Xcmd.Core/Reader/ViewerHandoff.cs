// @implements restore-workspace, release-handoff, open-viewers, agent-session-overview
using Xcmd.Core.Lifecycle;
using Xcmd.Core.Sessions;

namespace Xcmd.Core.Reader;

public sealed record InspectorHandoff(AgentSession Session, WindowPlacement Window)
{
    public string? ActivityAgent
    {
        get; init;
    }
    public string[]? ActivityRows
    {
        get; init;
    }
}

public sealed record ViewerHandoff(string[] Paths, int Index, string WorkingDirectory, ViewerDocument? Document,
    WindowPlacement Window, ViewerReadingState Reading);

public sealed record ViewerReadingState(FileViewMode? Mode, long FirstByte, double ScrollX, int CodePage,
    bool Wrap, bool Diff, bool Follow, bool InformationVisible)
{
    public int? DiffPosition
    {
        get; init;
    }
}
