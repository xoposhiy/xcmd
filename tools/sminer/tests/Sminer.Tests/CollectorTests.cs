// @tests collect-file-action-dataset
using System.Text.Json.Nodes;
using Sminer.Collection;
using Sminer.Dataset;
using Sminer.Hooks;
using Sminer.Labeling;
using Sminer.Tests.Infrastructure;

namespace Sminer.Tests;

public sealed class CollectorTests : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    public void Dispose() => directory.Dispose();

    [Fact]
    public async Task A_call_without_PostToolUse_is_dropped_after_the_timeout()
    {
        var collector = NewCollector();
        await collector.OnHook(PreToolUse(Agent.Codex, "call-1"));

        collector.DropCallsWithoutPost(DateTime.Now + Collector.PostTimeout + TimeSpan.FromMinutes(1));

        Assert.Equal(0, collector.InProgressCount);
        Assert.Equal(1, collector.Counters.Dropped(Agent.Codex));
        Assert.Equal(0, collector.Counters.Dropped(Agent.Claude));
        Assert.Contains("no PostToolUse", File.ReadAllText(directory.Path("dataset/dropped.jsonl")));
    }

    [Fact]
    public async Task A_call_waiting_for_PostToolUse_is_in_progress()
    {
        var collector = NewCollector();
        await collector.OnHook(PreToolUse(Agent.Claude, "call-1"));

        collector.DropCallsWithoutPost(DateTime.Now);

        Assert.Equal(1, collector.InProgressCount);
        Assert.Equal(0, collector.Counters.Dropped(Agent.Claude));
    }

    [Fact]
    public async Task A_file_event_that_ETW_delivers_after_the_end_of_its_call_is_counted()
    {
        var collector = NewCollector();
        await collector.OnHook(PreToolUse(Agent.Claude, "call-1"));
        var duringCall = DateTime.Now;
        await collector.OnHook(PostToolUse(Agent.Claude, "call-1"));

        collector.OnFileAccess(new FileAccessEvent(AgentProcess, @"C:\work\notes.md", AccessKind.Write, duringCall));

        Assert.Equal(1, collector.Counters.EventsAfterClose);
    }

    [Fact]
    public async Task A_file_event_after_the_end_of_a_call_and_outside_its_time_is_not_counted()
    {
        var collector = NewCollector();
        await collector.OnHook(PreToolUse(Agent.Claude, "call-1"));
        await collector.OnHook(PostToolUse(Agent.Claude, "call-1"));

        collector.OnFileAccess(new FileAccessEvent(AgentProcess, @"C:\work\notes.md", AccessKind.Write, DateTime.Now.AddSeconds(1)));

        Assert.Equal(0, collector.Counters.EventsAfterClose);
    }

    private const int AgentProcess = 20;
    private const int HookProcess = 40;

    private Collector NewCollector()
    {
        var processes = new ProcessTree();
        processes.Add(AgentProcess, 1, "codex.exe");
        processes.Add(HookProcess, AgentProcess, "sminer.exe");
        var homes = new AgentHomes(directory.Root, directory.Path("claude"), directory.Path("codex"));
        return new Collector(
            processes,
            () => Task.FromResult(true),
            () => { },
            new DatasetStore(directory.Path("dataset"), homes),
            homes,
            []);
    }

    private static HookMessage PostToolUse(Agent agent, string callId) => new(agent, HookProcess, new JsonObject
    {
        ["hook_event_name"] = "PostToolUse",
        ["session_id"] = "session-1",
        ["tool_use_id"] = callId,
        ["tool_name"] = "Bash",
        ["tool_input"] = new JsonObject { ["command"] = "echo" },
        ["tool_response"] = "",
    });

    private static HookMessage PreToolUse(Agent agent, string callId) => new(agent, HookProcess, new JsonObject
    {
        ["hook_event_name"] = "PreToolUse",
        ["session_id"] = "session-1",
        ["tool_use_id"] = callId,
        ["tool_name"] = "Bash",
    });
}
