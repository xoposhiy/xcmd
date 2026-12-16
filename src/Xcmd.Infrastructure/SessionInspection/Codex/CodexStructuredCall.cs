// @implements agent-session-overview, agent-session-file-actions
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.Sessions;

namespace Xcmd.Infrastructure.SessionInspection.Codex;

using Json;
using ToolCalls;
using Trace;

// A completed item call with the function call and the pending call that have the same call id.
// The item call is the main source; the other records fill the values that the item does not have.
internal sealed record CodexStructuredCall(TraceCall Call, TraceCall? Raw, PendingTool? Pending)
{
    public long RecordedStart => Math.Min(Call.Start, Raw?.Start ?? Pending?.Start ?? Call.Start);

    public string? Output => string.IsNullOrEmpty(Call.Output) ? Raw?.Output ?? Call.Output : Call.Output;

    public string? ToolName => string.IsNullOrEmpty(Call.ToolName) ? Raw?.ToolName ?? Pending?.Name : Call.ToolName;

    public IReadOnlyList<string> LinkedAgents => Call.LinkedAgents.Count > 0 ? Call.LinkedAgents : Raw?.LinkedAgents ?? [];

    public ToolInput? FileInput
    {
        get
        {
            if (Call.FileInput == null)
                return null;
            var originalInput = Raw?.FileInput;
            if (originalInput == null && Pending != null)
                originalInput = RecordedToolCall.Input(new(Pending.Name, TraceJson.Object(Pending.Input), Pending.Input));
            return originalInput == null ? Call.FileInput : CodexToolCall.MergeInput(Call.FileInput, originalInput);
        }
    }
}
