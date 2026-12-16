// @implements agent-session-overview, agent-session-turns-spending, agent-session-file-spending
namespace Xcmd.Core.Sessions;

public readonly record struct SessionContextByAction(decimal Read, decimal Write, decimal Other)
{
    public static SessionContextByAction operator +(SessionContextByAction left, SessionContextByAction right) =>
        new(left.Read + right.Read, left.Write + right.Write, left.Other + right.Other);

    public decimal Total => Read + Write + Other;

    public static SessionContextByAction For(TraceCall call, decimal weight)
    {
        var actions = SessionActionCounts.For(call);
        var read = actions.Reads > 0 ? 1 : 0;
        var write = actions.Writes > 0 ? 1 : 0;
        var kinds = read + write + (actions.Runs > 0 ? 1 : 0);
        if (kinds == 0)
            return new()
            {
                Other = weight
            };
        var share = weight / kinds;
        return new(share * read, share * write, weight - share * (read + write));
    }
}

internal sealed class SessionContextAttribution(IEnumerable<TraceCall> calls, IEnumerable<SessionDialogue> messages,
    Func<long, int, int> segmentAt, Dictionary<TraceCall, SessionToolResultContext> toolResults,
    Dictionary<TraceCall, SessionContextByAction> callContext)
{
    private readonly record struct Weight(int Segment, decimal Size, TraceCall? Call = null);
    private readonly record struct OwnRemainder(decimal StartupInput, decimal ReasoningOutput, bool Complete);

    private readonly Queue<TraceCall> results = new(calls.Where(call => call.Completed &&
        (call.DeliveredResult != null || call.HasMedia || !string.IsNullOrEmpty(call.Output))).OrderBy(Delivery));
    private readonly Queue<SessionDialogue> prompts = new(messages.Where(message => message.IsUser));
    private bool firstResponse = true;

    internal void Reset() => firstResponse = true;

    internal Dictionary<int, SessionContextAddition> For(SessionResponse response, SessionContextAddition addition, int owner)
    {
        var startup = firstResponse ? addition.Input : 0;
        var input = InputWeights(response, addition);
        firstResponse = false;

        var output = OutputWeights(response, owner);
        var reasoning = Math.Clamp((decimal)(response.Cost.Usage?.Reasoning ?? 0), 0, addition.Output);
        var allocations = AllocateInput(input, addition.Input - startup, owner);
        AddOutputAllocations(allocations, output, addition.Output - reasoning, owner);
        AddOwnRemainder(allocations, owner, new(startup, reasoning, addition.Complete));
        return allocations;
    }

    private List<Weight> OutputWeights(SessionResponse response, int owner)
    {
        var output = new List<Weight> { new(owner, response.Record.Message?.Length ?? 0) };
        foreach (var call in response.Calls)
            output.Add(ForCall(call, call.Input?.Length ?? 0));
        return output;
    }

    private Dictionary<int, SessionContextAddition> AllocateInput(List<Weight> input, decimal budget, int owner)
    {
        var allocations = new Dictionary<int, SessionContextAddition>();
        foreach (var (segment, tokens) in Allocate(input, budget, owner))
            allocations[segment] = new(tokens.Total, 0, false)
            {
                ByAction = tokens
            };
        return allocations;
    }

    private void AddOutputAllocations(Dictionary<int, SessionContextAddition> allocations, List<Weight> output,
        decimal budget, int owner)
    {
        foreach (var (segment, tokens) in Allocate(output, budget, owner))
        {
            var current = allocations.GetValueOrDefault(segment);
            allocations[segment] = current with
            {
                Output = tokens.Total,
                ByAction = current.ByAction + tokens
            };
        }
    }

    private static void AddOwnRemainder(Dictionary<int, SessionContextAddition> allocations, int owner, OwnRemainder remainder)
    {
        var own = allocations.GetValueOrDefault(owner);
        allocations[owner] = own with
        {
            Input = own.Input + remainder.StartupInput,
            StartupInput = remainder.StartupInput,
            Output = own.Output + remainder.ReasoningOutput,
            ByAction = own.ByAction + new SessionContextByAction { Other = remainder.ReasoningOutput },
            Complete = remainder.Complete
        };
    }

    private List<Weight> InputWeights(SessionResponse response, SessionContextAddition addition)
    {
        var received = new List<TraceCall>();
        while (results.TryPeek(out var call) && Before(Delivery(call), response))
            received.Add(results.Dequeue());

        var input = PromptWeights(response);
        // A request with both prompt text and tool results does not report their separate token counts.
        var linked = !firstResponse && addition.Complete && input.Count == 0 && received.Count > 0;
        var share = linked ? new SessionToolResultContext(addition.Input / received.Count, received.Count) : default;
        foreach (var result in received)
        {
            if (linked)
                toolResults.Add(result, share);
            var weight = linked ? 1 : result.Output?.Length ?? 0;
            input.Add(ForCall(result, weight));
        }
        return input;
    }

    private List<Weight> PromptWeights(SessionResponse response)
    {
        var input = new List<Weight>();
        while (prompts.TryPeek(out var prompt) && Before((prompt.At, prompt.Order), response))
            input.Add(new(segmentAt(prompt.At, prompt.Order), prompts.Dequeue().Text.Length));
        return input;
    }

    private Weight ForCall(TraceCall call, decimal size) => new(segmentAt(call.Start, call.EmissionOrder), size, call);

    private Dictionary<int, SessionContextByAction> Allocate(List<Weight> weights, decimal budget, int owner)
    {
        if (budget == 0)
            return [];
        var total = weights.Sum(weight => weight.Size);
        if (total == 0)
            return new()
            {
                [owner] = new()
                {
                    Other = budget
                }
            };

        var bySegment = new Dictionary<int, SessionContextByAction>();
        var remaining = budget;
        var positive = weights.Where(weight => weight.Size > 0).ToArray();
        for (var index = 0; index < positive.Length; index++)
        {
            var (segment, size, call) = positive[index];
            var share = index + 1 == positive.Length ? remaining : Math.Min(remaining, budget * size / total);
            var actions = call == null ? new SessionContextByAction { Other = share } : SessionContextByAction.For(call, share);
            if (call != null)
                callContext[call] = callContext.GetValueOrDefault(call) + actions;
            bySegment[segment] = bySegment.GetValueOrDefault(segment) + actions;
            remaining -= share;
        }
        return bySegment;
    }

    private static (long At, int Order) Delivery(TraceCall call) => call.DeliveredResult ?? (call.End, call.Id);

    private static bool Before((long At, int Order) point, SessionResponse response) =>
        point.CompareTo((response.At, response.Record.EmissionOrder)) < 0;
}
