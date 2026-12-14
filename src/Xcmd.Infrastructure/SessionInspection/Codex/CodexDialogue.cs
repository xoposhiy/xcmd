// @implements agent-session-overview
using Xcmd.Infrastructure.SessionInspection.Trace;

namespace Xcmd.Infrastructure.SessionInspection.Codex;

[Flags]
internal enum DialogueSource
{
    Event = 1, Response = 2, Item = 4
}

internal sealed class CodexDialogue(TraceRecords trace, string agent)
{
    private DialogueSource sources;

    internal void Add(string text, bool user, long at, int order, DialogueSource source)
    {
        if (string.IsNullOrWhiteSpace(text) || user && !TraceRecords.IsUserText(text))
            return;
        // Codex can record one visible message as an event, a response item and a completed item.
        if (trace.Dialogue.LastOrDefault() is { } previous && previous.Agent == agent && previous.IsUser == user &&
            previous.Text.Trim() == text.Trim() && !sources.HasFlag(source))
        {
            sources |= source;
            return;
        }
        trace.Dialogue.Add(new(agent, text, user, at, order));
        sources = source;
    }
}
