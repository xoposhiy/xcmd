// @implements agent-session-overview
using Xcmd.Core.Sessions;
using Xcmd.Infrastructure.SessionInspection.Trace;

namespace Xcmd.Infrastructure.SessionInspection.Codex;

[Flags]
internal enum DialogueSource
{
    Event = 1, Response = 2, Item = 4
}

internal sealed class CodexDialogue(TraceRecords trace)
{
    private DialogueSource sources;

    internal void Add(SessionDialogue message, DialogueSource source)
    {
        if (string.IsNullOrWhiteSpace(message.Text) || message.IsUser && !TraceRecords.IsUserText(message.Text))
            return;
        // Codex can record one visible message as an event, a response item and a completed item.
        if (trace.Dialogue.LastOrDefault() is { } previous && previous.Agent == message.Agent && previous.IsUser == message.IsUser &&
            previous.Text.Trim() == message.Text.Trim() && !sources.HasFlag(source))
        {
            sources |= source;
            return;
        }
        trace.Dialogue.Add(message);
        sources = source;
    }
}
