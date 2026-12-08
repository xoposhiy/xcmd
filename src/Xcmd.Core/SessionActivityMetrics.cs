// @implements inspect-agent-session
namespace Xcmd.Core;

public readonly record struct SessionActionCounts(int Reads, int Runs, int Writes, int FailedRuns)
{
    public static SessionActionCounts operator +(SessionActionCounts left, SessionActionCounts right) =>
        new(left.Reads + right.Reads, left.Runs + right.Runs, left.Writes + right.Writes, left.FailedRuns + right.FailedRuns);

    public static SessionActionCounts For(TraceCall call)
    {
        var reads = call.Files.Count(file => file.Action == "Read");
        var writes = call.Files.Count(file => file.Action == "Edit");
        var shell = call.RecordType == "Command execution" || call.ToolName?.Split('.')[^1] is
            "Bash" or "PowerShell" or "exec_command" or "shell_command";
        var runs = call.Files.Any(file => file.Action == "Execute") || (shell && reads + writes == 0) ? 1 : 0;
        return new(reads, runs, writes, call.Failed ? runs : 0);
    }
}

public sealed record SessionActivityMetrics(decimal AddedInputTokens, decimal ModelOutputTokens,
    int Responses, int ToolCalls, decimal ApiCost, int MissingCosts, int IncompleteContext)
{
    public decimal ContextTokensAdded => AddedInputTokens + ModelOutputTokens;
    public SessionContextByAction ContextByAction { get; init; }

    internal static SessionActivityMetrics For(IEnumerable<SessionResponseActivity> responses)
    {
        decimal input = 0, output = 0, cost = 0;
        var actions = new SessionContextByAction();
        int api = 0, calls = 0, missingCost = 0, incompleteContext = 0;
        foreach (var entry in responses)
        {
            calls += entry.Calls.Count;
            input += entry.Context.Input;
            output += entry.Context.Output;
            actions += entry.Context.ByAction;
            if (!entry.OwnsUsage) continue;
            var response = entry.Response;
            api += response.Record.IsRecorded ? 1 : 0;
            cost += response.Cost.Usd ?? 0;
            missingCost += response.Cost.Usd == null ? 1 : 0;
            if (!entry.Context.Complete) incompleteContext++;
        }
        return new(input, output, api, calls, cost, missingCost, incompleteContext) { ContextByAction = actions };
    }
}

public readonly record struct SessionContextAddition(decimal Input, decimal Output, bool Complete)
{
    public SessionContextByAction ByAction { get; init; }
}

internal sealed class SessionContextGrowth
{
    private decimal? previousSize = 0;

    internal SessionContextAddition Add(ResponseUsage? usage)
    {
        if (usage == null)
        {
            previousSize = null;
            return default;
        }

        var input = (decimal)usage.Input + usage.CacheRead + usage.CacheWrites.Values.Sum(value => (decimal)value);
        // The next input can include the previous input and the model's previous output.
        // A drop in size or a gap can hide new input, so only count the part we can see.
        var complete = previousSize is { } size && input >= size;
        var added = complete ? input - previousSize!.Value : 0;
        previousSize = input + usage.Output;
        return new(added, usage.Output, complete);
    }
}

public sealed record SessionResponseActivity(SessionResponse Response, string Number, SessionActionCounts Counts,
    IReadOnlyList<TraceCall> Calls, bool OwnsUsage, SessionContextAddition Context)
{
    public string? ToolBatchNumber { get; init; }
    public string Agent => Response.Agent;
    internal bool HasActivity => OwnsUsage || Calls.Count > 0;
    public long Start => OwnsUsage || Calls.Count == 0 ? Response.At : Calls.Min(call => call.Start);
    public long End => Calls.Select(call => call.End).Append(Start).Max();
}
