// @implements agent-session-overview, agent-session-turns-spending
namespace Xcmd.Core;

public readonly record struct SessionContextByAction(decimal Read, decimal Write, decimal Other)
{
    public static SessionContextByAction operator +(SessionContextByAction left, SessionContextByAction right) =>
        new(left.Read + right.Read, left.Write + right.Write, left.Other + right.Other);

    internal decimal Total => Read + Write + Other;

    internal static SessionContextByAction For(TraceCall call, string? text)
    {
        var length = (decimal)(text?.Length ?? 0);
        var actions = SessionActionCounts.For(call);
        var read = actions.Reads > 0 ? 1 : 0;
        var write = actions.Writes > 0 ? 1 : 0;
        var kinds = read + write + (actions.Runs > 0 ? 1 : 0);
        if (kinds == 0) return new(0, 0, length);
        var share = length / kinds;
        return new(share * read, share * write, length - share * (read + write));
    }
}

internal sealed class SessionContextAttribution(IEnumerable<TraceCall> calls, IEnumerable<SessionDialogue> messages,
    Func<long, int, int> segmentAt)
{
    private readonly Queue<TraceCall> results = new(calls.Where(call => call.Completed).OrderBy(call => call.End).ThenBy(call => call.Id));
    private readonly Queue<SessionDialogue> prompts = new(messages.Where(message => message.IsUser));
    private bool firstResponse = true;

    internal void Reset() => firstResponse = true;

    internal Dictionary<int, SessionContextAddition> For(SessionResponse response, SessionContextAddition addition, int owner)
    {
        var startup = firstResponse ? addition.Input : 0;
        firstResponse = false;
        var input = new Dictionary<int, SessionContextByAction>();
        while (results.TryPeek(out var call) && Before(call.End, call.Id, response))
            AddWeight(input, segmentAt(call.Start, call.EmissionOrder), SessionContextByAction.For(results.Dequeue(), call.Output));
        while (prompts.TryPeek(out var prompt) && Before(prompt.At, prompt.Order, response))
            AddWeight(input, segmentAt(prompt.At, prompt.Order), new(0, 0, prompts.Dequeue().Text.Length));

        var output = new Dictionary<int, SessionContextByAction> { [owner] = new(0, 0, response.Record.Message?.Length ?? 0) };
        foreach (var call in response.Calls)
            AddWeight(output, segmentAt(call.Start, call.EmissionOrder), SessionContextByAction.For(call, call.Input));
        var reasoning = Math.Clamp((decimal)(response.Cost.Usage?.Reasoning ?? 0), 0, addition.Output);
        var allocations = new Dictionary<int, SessionContextAddition>();
        foreach (var (segment, tokens) in Allocate(input, addition.Input - startup, owner))
            allocations[segment] = new(tokens.Total, 0, false) { ByAction = tokens };
        foreach (var (segment, tokens) in Allocate(output, addition.Output - reasoning, owner))
        {
            var current = allocations.GetValueOrDefault(segment);
            allocations[segment] = current with { Output = tokens.Total, ByAction = current.ByAction + tokens };
        }
        var own = allocations.GetValueOrDefault(owner);
        allocations[owner] = own with
        {
            Input = own.Input + startup,
            StartupInput = startup,
            Output = own.Output + reasoning,
            ByAction = own.ByAction + new SessionContextByAction(0, 0, reasoning),
            Complete = addition.Complete
        };
        return allocations;
    }

    private static void AddWeight(Dictionary<int, SessionContextByAction> weights, int segment, SessionContextByAction weight) =>
        weights[segment] = weights.GetValueOrDefault(segment) + weight;

    private static IEnumerable<KeyValuePair<int, SessionContextByAction>> Allocate(
        Dictionary<int, SessionContextByAction> weights, decimal budget, int owner)
    {
        if (budget == 0) yield break;
        var total = weights.Values.Sum(weight => weight.Total);
        if (total == 0)
        {
            yield return new(owner, new(0, 0, budget));
            yield break;
        }
        var remaining = budget;
        var positive = weights.Where(pair => pair.Value.Total > 0).ToArray();
        for (var index = 0; index < positive.Length; index++)
        {
            var (segment, weight) = positive[index];
            var share = index + 1 == positive.Length ? remaining : Math.Min(remaining, budget * weight.Total / total);
            var read = Math.Min(share, share * weight.Read / weight.Total);
            var write = Math.Min(share - read, share * weight.Write / weight.Total);
            yield return new(segment, new(read, write, share - (read + write)));
            remaining -= share;
        }
    }

    private static bool Before(long at, int order, SessionResponse response) =>
        at < response.At || at == response.At && order < response.Record.EmissionOrder;
}
