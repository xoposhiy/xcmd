// @implements agent-session-turns-spending
using System.Globalization;

namespace Xcmd.Core.Sessions;

internal sealed class SessionActivityTimeline
{
    private sealed record AgentActivity(IReadOnlyList<SessionActivityRow> Rows, IReadOnlyList<SessionResponseActivity> Entries);
    private sealed record AgentGroupInput(string Agent, SessionDialogue[] Dialogue, string[] Numbers,
        List<SessionResponseActivity>[] Groups);

    private sealed class AgentGroupBuilder(SessionActivityTimeline timeline, AgentGroupInput input)
    {
        private readonly List<SessionActivityRow> rows = [];
        private readonly List<SessionResponseActivity> aggregate = [];

        public AgentActivity Build()
        {
            for (var slot = 0; slot < input.Groups.Length; slot++)
            {
                timeline.token.ThrowIfCancellationRequested();
                AddGroup(slot);
            }
            return new(rows, aggregate);
        }

        private void AddGroup(int slot)
        {
            var group = input.Groups[slot];
            var index = slot - 1;
            var number = input.Numbers[slot];
            var childPrefix = index >= 0 && input.Dialogue[index].IsUser ? WithNumber(number, 0) : number;
            var agents = timeline.LinkedAgents(group).ToArray();
            var children = agents.Select((child, childIndex) => timeline.BuildAgent(child.Agent,
                agents.Length == 1 ? childPrefix : WithNumber(childPrefix, childIndex + 1), child.Spawn)).ToArray();
            var selected = group.Concat(children.SelectMany(child => child.Entries)).ToArray();
            timeline.entries.AddRange(group);
            aggregate.AddRange(selected);
            if (index < 0)
                return;
            var message = input.Dialogue[index];
            var end = group.Where(entry => entry.HasActivity).Select(entry => entry.End).Append(message.At).Max();
            if (index + 1 < input.Dialogue.Length && !input.Dialogue[index + 1].IsUser)
                end = Math.Max(end, input.Dialogue[index + 1].At);
            rows.Add(new($"message/{input.Agent}/{message.Order}", number, message.Text, message, selected,
                selected.Aggregate(default(SessionActionCounts), (sum, entry) => sum + entry.Counts))
            {
                Children = children.SelectMany(child => child.Rows).ToArray(),
                ActiveUntil = end
            });
        }
    }

    private sealed record ResponseGroupInput(string Agent, SessionDialogue[] Dialogue, string[] Numbers, decimal? Inherited);

    private sealed class ResponseGroupBuilder
    {
        private readonly SessionActivityTimeline timeline;
        private readonly ResponseGroupInput input;
        private readonly List<SessionResponseActivity>[] groups;
        private readonly ToolBatches toolBatches;
        private readonly SessionContextGrowth context;
        private readonly SessionContextAttribution attribution;
        private readonly Queue<SessionContextReset> pendingResets;

        public ResponseGroupBuilder(SessionActivityTimeline timeline, ResponseGroupInput input)
        {
            this.timeline = timeline;
            this.input = input;
            groups = Enumerable.Range(0, input.Dialogue.Length + 1).Select(_ => new List<SessionResponseActivity>()).ToArray();
            toolBatches = new(input.Dialogue, input.Numbers);
            context = new(input.Inherited);
            attribution = new(timeline.responses[input.Agent].SelectMany(response => response.Calls), input.Dialogue,
                (at, order) => SegmentAt(input.Dialogue, at, order), timeline.ToolResults, timeline.CallContext);
            pendingResets = new(timeline.resets[input.Agent].OrderBy(reset => reset.At).ThenBy(reset => reset.Order));
        }

        public List<SessionResponseActivity>[] Build()
        {
            foreach (var response in timeline.responses[input.Agent].OrderBy(response => response.At).ThenBy(response => response.Record.EmissionOrder))
            {
                timeline.token.ThrowIfCancellationRequested();
                AddResponse(response);
            }
            return groups;
        }

        private void AddResponse(SessionResponse response)
        {
            if (response.Record.IsRecorded && StartsNewHistory(pendingResets, response))
            {
                context.Reset();
                attribution.Reset();
            }
            var own = SegmentAt(input.Dialogue, response.At, response.Record.EmissionOrder);
            var calls = response.Calls.ToLookup(call => SegmentAt(input.Dialogue, call.Start, call.EmissionOrder));
            var batch = calls.Count == 0 ? null : toolBatches.Number(response, calls.Min(group => group.Key));
            var growth = response.Record.IsRecorded ? context.Add(response.Cost.Usage) : default;
            var additions = response.Record.IsRecorded ? attribution.For(response, growth, own) : [];
            if (response.Record.IsRecorded)
                timeline.contextAfter[response] = context.Size;
            foreach (var segment in additions.Keys.Concat(calls.Select(group => group.Key)).Append(own).Distinct())
            {
                var operations = calls[segment].ToArray();
                var counts = operations.Aggregate(default(SessionActionCounts), (sum, call) => sum + SessionActionCounts.For(call));
                groups[segment].Add(new(response, input.Numbers[segment], counts, operations, segment == own, additions.GetValueOrDefault(segment))
                {
                    ToolBatchNumber = batch
                });
            }
        }
    }

    private readonly Dictionary<string, IReadOnlyList<SessionActivityRow>> byAgent = [];
    private readonly List<SessionResponseActivity> entries = [];
    private readonly HashSet<string> linked = [];
    private readonly ILookup<string, SessionResponse> responses;
    private readonly ILookup<string, SessionDialogue> messages;
    private readonly Dictionary<string, string> streams;
    private readonly ILookup<string, SessionContextReset> resets;
    private readonly IReadOnlySet<string> forks;
    private readonly Dictionary<SessionResponse, decimal?> contextAfter = [];
    private readonly CancellationToken token;

    internal IReadOnlyList<SessionActivityRow> Main
    {
        get;
    }
    internal IReadOnlyDictionary<string, IReadOnlyList<SessionActivityRow>> Agents => byAgent;
    internal IReadOnlyList<SessionResponseActivity> Responses
    {
        get;
    }
    internal Dictionary<TraceCall, SessionToolResultContext> ToolResults { get; } = new(ReferenceEqualityComparer.Instance);
    internal Dictionary<TraceCall, SessionContextByAction> CallContext { get; } = new(ReferenceEqualityComparer.Instance);

    internal SessionActivityTimeline(SessionTrace trace, CancellationToken token)
    {
        this.token = token;
        responses = trace.Responses.ToLookup(response => response.Agent);
        messages = trace.Dialogue.ToLookup(message => message.Agent);
        resets = trace.ContextResets.ToLookup(reset => reset.Agent);
        forks = trace.ForkedAgents;
        streams = trace.AgentStreams.GroupBy(pair => NormalizeStream(pair.Value), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Key, StringComparer.OrdinalIgnoreCase);
        Main = WithPauses(BuildAgent(SessionTrace.MainAgent, "").Rows).ToArray();

        var index = 0;
        foreach (var agent in trace.Agents.Concat(messages.Select(group => group.Key)).Distinct())
        {
            if (linked.Contains(agent))
                continue;
            BuildAgent(agent, "A" + (++index).ToString(CultureInfo.InvariantCulture));
        }

        Responses = entries.OrderBy(item => item.Start).ThenBy(item => item.Response.Index).ToArray();
    }

    private AgentActivity BuildAgent(string agent, string prefix, SessionResponse? spawn = null)
    {
        linked.Add(agent);
        var dialogue = messages[agent].OrderBy(message => message.At).ThenBy(message => message.Order).ToArray();
        var numbers = SegmentNumbers(prefix, dialogue);
        var groups = GroupResponses(agent, dialogue, numbers, InheritedContext(agent, spawn));
        var activity = new AgentGroupBuilder(this, new(agent, dialogue, numbers, groups)).Build();
        if (agent != SessionTrace.MainAgent)
            byAgent.Add(agent, activity.Rows);
        return activity;
    }

    // A fork's history starts as the parent's history after the spawning response, which the parent already counted.
    private decimal? InheritedContext(string agent, SessionResponse? spawn) =>
        !forks.Contains(agent) ? 0 : spawn != null ? contextAfter.GetValueOrDefault(spawn) : null;

    private List<SessionResponseActivity>[] GroupResponses(string agent, SessionDialogue[] dialogue, string[] numbers, decimal? inherited) =>
        new ResponseGroupBuilder(this, new(agent, dialogue, numbers, inherited)).Build();

    private static bool StartsNewHistory(Queue<SessionContextReset> pending, SessionResponse response)
    {
        var reset = false;
        while (pending.TryPeek(out var next) && (next.At < response.At || next.At == response.At && next.Order < response.Record.EmissionOrder))
        {
            pending.Dequeue();
            reset = true;
        }
        return reset;
    }

    // Numbers the tool call batches of the responses in each dialogue segment.
    private sealed class ToolBatches(SessionDialogue[] dialogue, string[] numbers)
    {
        private readonly int[] counts = new int[numbers.Length];

        public string Number(SessionResponse response, int segment)
        {
            var block = segment == 0 || dialogue[segment - 1].IsUser ? WithNumber(numbers[segment], 0) : numbers[segment];
            return response.Record.IsRecorded ? WithNumber(block, ++counts[segment]) : block + ".?";
        }
    }

    private static string[] SegmentNumbers(string prefix, IReadOnlyList<SessionDialogue> dialogue)
    {
        var numbers = new string[dialogue.Count + 1];
        var turn = 0;
        var reply = 0;
        var prompt = WithNumber(prefix, 0);
        numbers[0] = prompt;
        if (prefix.Length > 0 && !dialogue.Any(message => message.IsUser))
            prompt = prefix;
        for (var index = 0; index < dialogue.Count; index++)
        {
            if (dialogue[index].IsUser)
            {
                prompt = WithNumber(prefix, ++turn);
                reply = 0;
                numbers[index + 1] = prompt;
            }
            else
                numbers[index + 1] = WithNumber(prompt, ++reply);
        }
        return numbers;
    }

    private static int SegmentAt(SessionDialogue[] dialogue, long at, int order)
    {
        var first = 0;
        var last = dialogue.Length;
        while (first < last)
        {
            var middle = first + (last - first) / 2;
            var message = dialogue[middle];
            if (message.At < at || message.At == at && message.Order <= order)
                first = middle + 1;
            else
                last = middle;
        }
        return first;
    }

    private IEnumerable<(string Agent, SessionResponse Spawn)> LinkedAgents(IEnumerable<SessionResponseActivity> group)
    {
        foreach (var entry in group)
            foreach (var id in entry.Calls.SelectMany(call => call.LinkedAgents))
                if (streams.TryGetValue(NormalizeStream(id), out var agent) && linked.Add(agent))
                    yield return (agent, entry.Response);
    }

    private static IEnumerable<SessionActivityRow> WithPauses(IReadOnlyList<SessionActivityRow> rows)
    {
        long? end = null;
        foreach (var row in rows)
        {
            var gap = row.Message!.At - end;
            if (row.Message.IsUser && gap > SessionActivityReport.WaitingThreshold)
                yield return new("wait/" + row.Key, "", "Waiting for the user", null, [], default)
                {
                    Waiting = gap
                };
            yield return row;
            end = Math.Max(end ?? row.Message.At, row.ActiveUntil ?? row.Message.At);
        }
    }

    private static string NormalizeStream(string stream) => stream.StartsWith("agent-", StringComparison.Ordinal) ? stream[6..] : stream;

    private static string WithNumber(string prefix, int number) =>
        (prefix.Length == 0 ? "" : prefix + ".") + number.ToString(CultureInfo.InvariantCulture);
}
