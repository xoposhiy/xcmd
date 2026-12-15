// @implements agent-session-overview, agent-session-file-actions
using Xcmd.Core.Sessions;

namespace Xcmd.Infrastructure.SessionInspection.Codex;

using ToolCalls;
using Trace;

internal sealed partial class CodexTraceReader
{
    internal void Finish()
    {
        responses.Boundary(trace.Last, stream.Line);
        var expanded = AddStructuredCalls();
        AddRawCalls(expanded);
        foreach (var (id, tool) in pending)
            if (!runtimeIds.Contains(id))
                trace.AddPending(agent, tool with
                {
                    Response = responses.Resolve(tool.Response)
                });
    }

    private void AddRawCalls(HashSet<int> expanded)
    {
        var ends = structured.Select(row => row.Call.End).Order().ToArray();
        foreach (var (id, tool, call) in raw)
        {
            if (runtimeIds.Contains(id) || expanded.Contains(call.EmissionOrder))
                continue;
            if (tool is "exec_command" or "apply_patch" && HasNestedCall(ends, call))
                continue;
            trace.Calls.Add(call with
            {
                Response = responses.Resolve(call.Response),
                FileResult = fileResults.For(call.EmissionOrder)
            });
        }
    }

    private static bool HasNestedCall(long[] sortedEnds, TraceCall call)
    {
        var i = Array.BinarySearch(sortedEnds, call.Start);
        if (i < 0)
            i = ~i;
        return i < sortedEnds.Length && sortedEnds[i] <= call.End;
    }

    private HashSet<int> AddStructuredCalls()
    {
        var rawCalls = raw.ToLookup(row => row.Id, row => row.Call);
        var windows = new EnvelopeWindows(envelopes);
        var expanded = new HashSet<int>();
        foreach (var (id, call) in structured.OrderBy(row => row.Call.Start).ThenBy(row => row.Call.EmissionOrder))
        {
            var sources = new CodexStructuredCall(call, rawCalls[id].FirstOrDefault(), pending.GetValueOrDefault(id));
            var start = sources.RecordedStart;
            var envelope = windows.ActiveAt(start);
            var (response, order) = responses.Tool(id);
            var link = new EmissionLink(response, order, sources.Raw?.DeliveredResult);
            if (response == null && envelope != null)
            {
                link = new(envelope.Key, envelope.Order, (envelope.End, envelope.ResultOrder));
                expanded.Add(envelope.Order);
            }
            trace.Calls.Add(Merge(sources, start, link));
        }
        return expanded;
    }

    private TraceCall Merge(CodexStructuredCall sources, long start, EmissionLink link)
    {
        var call = sources.Call;
        var response = link.Response ?? responses.Runtime(start);
        return call with
        {
            Start = start,
            Response = responses.Resolve(response) ?? responses.Missing(start, call.Id),
            EmissionOrder = link.Order == 0 ? call.EmissionOrder : link.Order,
            DeliveredResult = link.Delivered,
            Output = sources.Output,
            FileInput = sources.FileInput,
            FileResult = CodexToolCall.MergeResult(call.FileResult,
                sources.Raw == null ? null : fileResults.For(sources.Raw.EmissionOrder)),
            JavaScript = scripts.GetValueOrDefault(link.Order),
            ToolName = sources.ToolName,
            LinkedAgents = sources.LinkedAgents
        };
    }

    // The model response that emitted a call, the call's emission order and where its result was delivered.
    private sealed record EmissionLink(ResponseKey? Response, int Order, (long At, int Order)? Delivered);

    // Shell envelopes (exec, wait, exec_command, apply_patch) that are open at the given moment; the latest one wins.
    private sealed class EnvelopeWindows(IEnumerable<ToolEnvelope> envelopes)
    {
        private readonly ToolEnvelope[] windows = envelopes.OrderBy(window => window.Start).ToArray();
        private readonly PriorityQueue<ToolEnvelope, (long, int)> active = new();
        private int next;

        public ToolEnvelope? ActiveAt(long moment)
        {
            while (next < windows.Length && windows[next].Start <= moment)
            {
                var window = windows[next++];
                active.Enqueue(window, (-window.Start, -window.Order));
            }
            while (active.TryPeek(out var candidate, out _) && candidate.End < moment)
                active.Dequeue();
            return active.TryPeek(out var envelope, out _) ? envelope : null;
        }
    }
}
