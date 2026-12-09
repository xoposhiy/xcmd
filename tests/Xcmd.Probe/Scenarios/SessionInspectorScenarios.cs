// @tests agent-session-overview, agent-session-turns-spending, open-viewers, view-recent-agent-sessions
using Avalonia.Controls;
using Avalonia.Input;
using Xcmd.Core;
using Xcmd.Probe.Infrastructure;
using static Xcmd.Probe.Infrastructure.AgentSessionFixture;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Scenarios;

public static class SessionInspectorScenarios
{
    public static IReadOnlyList<Scenario> All { get; } =
    [
        new("session-inspector-codex", "Archived child calls and nested commands count once", async c =>
        {
            var fixture = new InspectorTranscripts(c);
            fixture.Codex();
            var trace = (await fixture.Reader.ReadActivityAsync(fixture.Session, default)).Trace;
            Equal(10, trace.Calls.Count, "The outer execution request does not duplicate the command");
            var nested = trace.Calls.Single(call => call.Title == "dotnet test");
            Equal("Run the panel scenarios", trace.ResponseFor(nested)?.Record.Message, "The inner command uses the enclosing response");
            Equal(2, trace.Agents.Count, "Linked child in archived sessions");
            Equal(0m, trace.TotalCost, "A transcript without usage adds no cost");
        }),
        new("session-inspector-claude", "Claude records retain agent scope and report partial records", async c =>
        {
            var fixture = new InspectorTranscripts(c);
            fixture.Claude(c.AgentSessions.Claude);
            var trace = (await fixture.Reader.ReadActivityAsync(c.AgentSessions.Claude, default)).Trace;
            Equal(3, trace.Calls.Count, "Two main calls and one child call completed");
            Equal("claude-fixture", trace.Model, "The trace contains the recorded model");
            Check(trace.Note?.Contains("unreadable") == true && trace.Note.Contains("Awaiting"), "Partial records are reported");
        }),
        new("session-inspector-api-cost-codex", "Price each Codex response once at its model's snapshot rate", async c =>
        {
            var fixture = new InspectorTranscripts(c);
            fixture.CodexCost();
            var trace = (await fixture.Reader.ReadActivityAsync(fixture.Session, default)).Trace;
            Equal(5, trace.Responses.Count, "Each thread has its own response IDs and repeated usage adds no interval");
            Equal(1.065m, trace.TotalCost, "The session counts the long-context response, child response and final answer");
            var first = trace.Responses[0];
            Equal(0.955m, first.Cost.Usd, "Long context applies to uncached input, cache reads and writes, and output");
            Equal(800L, first.Cost.Usage?.Reasoning, "Reasoning is included in output");
            Equal("Get-Content src/Main.cs,dotnet test", string.Join(',', first.Calls.Select(call => call.Title)),
                "The response uses emission order even when results arrive in reverse order");
            Check(first.Calls[0].Start < first.Calls[1].Start && first.Calls[0].End > first.Calls[1].End,
                "The tool calls retain their recorded parallel intervals");
            Equal("Usage unavailable", trace.Responses[2].Cost.Unavailable, "A missing response stays between priced responses");
            Check(!trace.Responses[^1].Calls.Single().Completed, "A response shows a tool call while it waits for a result");
        }),
        new("session-inspector-api-cost-legacy", "Use per-response Codex totals from older transcripts", async c =>
        {
            var fixture = new InspectorTranscripts(c);
            fixture.LegacyCodexCost();
            var trace = (await fixture.Reader.ReadActivityAsync(fixture.Session, default)).Trace;
            Equal(2, trace.Responses.Count, "Repeated token count events do not add responses");
            Equal(0.08m, trace.TotalCost, "Older usage uses the dated model alias and one charge for each answer");
            Equal(1, trace.Responses[0].Calls.Count, "Usage written after a result is associated with its call");
            Equal(0, trace.Responses[1].Calls.Count, "The final message has its own charge");
        }),
        new("session-inspector-api-cost-claude", "Price Claude messages once with cache duration and context rates", async c =>
        {
            var fixture = new InspectorTranscripts(c);
            fixture.ClaudeCost(c.AgentSessions.Claude);
            var trace = (await fixture.Reader.ReadActivityAsync(c.AgentSessions.Claude, default)).Trace;
            Equal(4, trace.Responses.Count, "Content records for the same message share one charge");
            Equal(0.03575m, trace.TotalCost, "Only the priced message contributes and Fast mode uses standard rates");
            Equal(2, trace.Responses[0].Calls.Count, "Both Claude tool calls belong to the same message");
            Equal(1000L, trace.Responses[0].Cost.Usage?.Reasoning, "Thinking is part of the recorded output");
            Equal("No API rates for claude-unknown", trace.Responses[1].Cost.Unavailable, "The tooltip can explain an unknown model");
            Equal("Usage unavailable", trace.Responses[2].Cost.Unavailable, "The tooltip can explain a missing usage record");
            Equal("Cache write duration unavailable", trace.Responses[3].Cost.Unavailable, "An unknown cache rate leaves the charge unavailable");
        }),
        new("session-inspector-modeless", "Browse sessions and open independent inspectors while another session stays open", async c =>
        {
            var fixture = new InspectorTranscripts(c);
            fixture.Codex();
            fixture.Claude(c.AgentSessions.Claude);
            await ChooseAsync(c, Key.F1, "All Agent Sessions");
            await c.KeyAsync(Key.F3);
            var probe = new InspectorProbe(c);
            await probe.Ready("Trace the refresh handler");
            var first = probe.Window;
            c.Window.Activate();
            await c.KeyAsync(Key.End);
            Equal(c.AgentSessions.Claude, Table(c.Window.Left).SelectedItem, "The workspace still accepts cursor keys");
            await c.KeyAsync(Key.F3);
            await WorkspaceProbe.WaitAsync(() => c.Window.SessionInspectors.Count == 2);
            Check(probe.HasText(c.AgentSessions.Claude.DisplayTopic), "The second window shows the newly selected session");
            Check(!c.Window.HasOpenDialog && c.Window.SessionInspectors.All(w => w.Owner == null), "Inspectors are independent top-level windows");
            await probe.Key(Key.Escape);
            Equal(first, probe.Window, "Closing the second viewer keeps the first viewer");
            Check(probe.HasText("Trace the refresh handler"), "The first viewer keeps its page");
            await probe.Key(Key.Escape);
        }),
        new("session-inspector-missing", "File menu opens an unavailable session and can retry an empty local trace", async c =>
        {
            var fixture = new InspectorTranscripts(c);
            await ChooseAsync(c, Key.F1, "Claude Code");
            await MainMenuProbe.InvokeFileCommandAsync(c, "View file, commit or session");
            var probe = new InspectorProbe(c);
            await probe.Ready("Cannot read this session");
            fixture.EmptyClaude(c.AgentSessions.Claude);
            await probe.Click("Read again");
            await probe.Ready("No user prompts or agent replies");
            Check(probe.HasText("No recorded file reads or writes"), "An empty session explains the empty trace and file tree");
            await probe.Key(Key.Escape);
            Check(c.Window.SessionInspector == null, "A session without events can close normally");
        }),
        new("session-inspector-close-loading", "Closing an inspector stops the read and immediately restores the session list", async c =>
        {
            var cancelled = InspectorProbe.WaitForCancelledRead(c.AgentSessions);
            await ChooseAsync(c, Key.F1, "All Agent Sessions");
            await c.KeyAsync(Key.F3);
            var probe = new InspectorProbe(c);
            await probe.Ready("Reading session");
            await probe.Key(Key.Escape);
            await cancelled.WaitAsync(TimeSpan.FromSeconds(2));
            await c.KeyAsync(Key.Down);
            Equal(c.AgentSessions.Claude, Table(c.Window.Left).SelectedItem, "Keyboard navigation resumes in the source panel");
        })
    ];
}
