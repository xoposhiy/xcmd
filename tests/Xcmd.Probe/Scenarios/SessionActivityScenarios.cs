// @tests agent-session-overview, agent-session-turns-spending, agent-session-file-spending, agent-session-orientation, agent-session-file-actions, agent-session-failures, open-viewers, recognize-file-types, file-icons
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.VisualTree;
using Xcmd.Core.Sessions;
using Xcmd.Probe.Infrastructure;
using static Xcmd.Probe.Infrastructure.AgentSessionFixture;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Scenarios;

internal static class SessionActivityScenarios
{
    internal static IReadOnlyList<Scenario> All
    {
        get;
    } =
    [
        new("session-activity-context-histories", "Count context once across compaction and forked agents", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            var claude = await fixture.Read(fixture.ClaudeHistories());
            Equal(6, claude.Totals.Responses, "The copy of the spawning response in the fork's file is not a separate response");
            Equal(0, claude.Totals.IncompleteContext, "Compaction and a fork keep the Claude context total complete");
            Equal(190m + 35m + 18m + 10m, claude.Totals.ContextTokensAdded,
                "After compaction the new history counts in full, and the fork counts only growth after the parent's history");
            Equal(160m, claude.Totals.StartupContextTokens, "Startup counts the original input and the first input after compaction");
            var fork = claude.Responses.Where(entry => entry.Agent != SessionTrace.MainAgent && entry.OwnsUsage).ToArray();
            Equal(0m, fork[0].Context.Input, "The fork's first request repeats the parent's history and adds no input");

            var codex = await fixture.Read(fixture.CodexHistories());
            Equal(0, codex.Totals.IncompleteContext, "Compaction and a fork keep the Codex context total complete");
            Equal(180m + 40m + 10m + 20m, codex.Totals.ContextTokensAdded,
                "After compaction the new history counts in full, and the fork counts only growth after the parent's history");
            Equal(155m, codex.Totals.StartupContextTokens, "A fork contributes only its added startup input");
            Equal("/root/review", codex.AgentRows.Keys.Single(), "The spawn event links the call to the forked agent");
            Equal(1, codex.Trace.Calls.Count(call => call.Title.Contains("Copied.md", StringComparison.Ordinal)),
                "The parent's records copied into the fork's file are read once");
        }),
        new("session-activity-offline-transcripts", "Build activity from Codex and Claude transcripts", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            var codex = await fixture.Read(fixture.Codex());
            Equal(180m, codex.Totals.ContextTokensAdded, "New context counts only input growth and new output across both agents");
            Equal(140m, codex.Totals.AddedInputTokens, "Input growth excludes the repeated context regardless of cache use");
            Equal(40m, codex.Totals.ModelOutputTokens, "Each response adds its generated output once, even after a context drop");
            Equal(120m, codex.Totals.StartupContextTokens, "Startup includes the full first input for the main and linked agents");
            var split = codex.Totals.ContextByAction;
            Check(split.Read > 0 && split.Write > 0 && split.Other > 0, "The added context includes reads, writes and other recorded actions");
            Check(Math.Abs(codex.Totals.ContextTokensAdded - codex.Totals.StartupContextTokens - split.Total) < 0.000001m,
                "Startup and the action split account for the added context once");
            Equal(1, codex.Totals.IncompleteContext, "A shorter request can hide new input and makes the context total partial");
            Equal(4, codex.Totals.Responses, "Four API responses share the tool evidence");
            Equal(0.001115m, codex.Totals.ApiCost, "Each Codex response is priced once, including all cached and repeated input");
            Equal(7, codex.Totals.ToolCalls, "The report counts main and linked tool calls");
            Equal(1, codex.Timeline.Count(row => row.Waiting.HasValue), "The gap between prompts is shown separately");
            var segments = codex.Timeline.Where(row => row.Message != null).ToArray();
            Equal(5, segments.Length, "Only user prompts and visible replies open segments, including consecutive replies from one API response");
            Equal("1,1.1,1.2,2,2.1", string.Join(',', segments.Select(row => row.Number)), "Prompts advance the top-level number and replies advance the subnumber");
            Equal(SessionActivityFixture.FullPrompt, segments[0].Message!.Text, "The original multiline prompt is preserved");
            Equal(SessionActivityFixture.FullReply, segments[1].Message!.Text, "The original multiline reply is preserved across duplicate record types");
            Equal(SessionActivityFixture.NextReply, segments[2].Caption, "A second visible reply has its own row");
            Equal(2, codex.Measure(segments[0].Responses).ToolCalls, "Both tool batches before the reply belong to the prompt");
            var promptContext = codex.Measure(segments[0].Responses);
            var replyContext = codex.Measure(segments[1].Responses);
            Equal(70m, promptContext.StartupContextTokens, "The first prompt is part of the full recorded input before the first tool call");
            Equal(50m, replyContext.StartupContextTokens, "The spawning segment includes the linked agent's initial context");
            Check(promptContext.ContextByAction.Write == 0 && replyContext.ContextByAction.Write > 0,
                "The edit contributes context to the reply that issued it even though the API response started earlier");
            Check(Math.Abs(promptContext.ContextTokensAdded + replyContext.ContextTokensAdded - 170m) < 0.000001m,
                "Selecting both segments accounts for their context once");
            Equal(0.000590m, codex.Measure(segments[0].Responses).ApiCost, "The selected segment sums all of its API calls");
            Equal(0.000590m, codex.MeasureOwnRow(segments[0]).ApiCost, "The prompt row sums the responses that start there");
            Equal(0m, codex.MeasureOwnRow(segments[1]).ApiCost, "The reply row does not repeat prompt or linked agent costs");
            Equal(4, codex.Measure(segments[1].Responses).ToolCalls, "Work starting on or after the reply belongs to that reply");
            Equal(0, codex.Measure(segments[2].Responses).ToolCalls, "The final reply of the first prompt has no tool calls");
            Equal(1, segments[3].Counts.FailedRuns, "A failed test marks the segment where it ran");
            Equal(1, codex.Measure(segments[3].Responses).ToolCalls, "A call started before the first reply stays with the prompt when it completes later");
            Equal(0, codex.Measure(segments[4].Responses).ToolCalls, "The final reply does not acquire a late tool result");
            var linkedRow = codex.AgentRows.Values.Single().Single();
            Equal("1.1.1", linkedRow.Number, "Linked work is numbered under the spawning segment");
            Equal(0.000275m, codex.MeasureOwnRow(linkedRow).ApiCost, "The linked agent row includes its own response cost");
            Equal("tdd", codex.Skills.Single().Name, "Reading a SKILL.md records the skill");
            Equal("context7", codex.Servers.Single().Name, "Structured MCP calls identify their server");
            var files = SessionActivityFiles.For(codex.Trace, codex.Responses);
            var edit = files.Single(file => file.Path == "src/Main.cs");
            Equal(1, edit.Writes, "A structured edit records a repository file");
            Equal("1.0.1", files.Single(file => file.Path == "docs/README.md").ToolBatchNumber,
                "The first tool batch starts before the first reply");
            Equal("1.0.2", edit.ToolBatchNumber, "A write-only file uses the API batch of its first edit");
            var skillFile = files.Single(file => file.External && file.Reads == 1);
            Equal(edit.ToolBatchNumber, skillFile.ToolBatchNumber, "Calls from one API response share a number across visible replies");
            var replyFiles = SessionActivityFiles.For(codex.Trace, segments[1].Responses);
            Equal(edit.ToolBatchNumber, replyFiles.Single(file => file.Path == edit.Path).ToolBatchNumber,
                "Selecting a later block keeps the original API batch number");
            Equal("1.1.1.1", files.Single(file => file.Path.EndsWith(SessionActivityFixture.LongFileName, StringComparison.Ordinal)).ToolBatchNumber,
                "A linked agent's batch keeps its trace prefix");

            var claude = await fixture.Read(fixture.Claude());
            Equal(120m, claude.Totals.ContextTokensAdded, "Claude cache writes establish the input size and a later cache read does not add that input again");
            Equal(100m, claude.Totals.StartupContextTokens, "Claude startup includes initial cache writes and the first prompt");
            Equal(1, claude.Totals.IncompleteContext, "Unavailable Claude context is tracked");
            Equal(0.0011m, claude.Totals.ApiCost, "Claude cost includes cache writes, cache reads and model output");
            Equal(1, claude.Totals.MissingCosts, "Missing child usage makes the API cost partial");
            Equal("review", claude.Skills.Single().Name, "An explicit Skill call records its name");
            Equal("github", claude.Servers.Single().Name, "The Claude tool name identifies the MCP server");
            Equal("1.0.1", claude.AgentRows.Values.Single().Single().Number, "Claude agent results link the child transcript before the first reply");
            Equal("docs/Guide.md", SessionActivityFiles.For(claude.Trace, claude.Responses).Single().Path, "Claude Read uses the recorded path");
        }),
        new("session-activity-inspector-window", "Open the offline inspector with F3 and browse turns, files and calls", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            var session = fixture.Codex();
            await ChooseAsync(c, Key.F2, "Codex");
            await c.KeyAsync(Key.F3);
            var probe = new SessionActivityProbe(c);
            await probe.Ready(SessionActivityFixture.FirstPrompt);
            Equal(WindowState.Maximized, probe.Window.WindowState, "F3 opens the inspector maximized");
            await probe.CaptureMaximizedAsync("session-activity-maximized");
            var idProbe = new InspectorProbe(c);
            await idProbe.CheckSessionId(session.Id, "SessionActivity.sessionIdValue");
            Check(probe.HasText("Waiting for the user"), "The timeline shows a long pause between messages");
            foreach (var (id, label) in new[] { ("infoTitle", "Info"), ("traceTitle", "Trace"), ("detailsTitle", "Details") })
                Equal(label, probe.Control<TextBlock>(id).Text, "The panel displays its name");
            Check(!probe.HasText("Get-Content"), "Technical calls do not appear in Trace");
            Equal("API cost", probe.Control<TextBlock>("traceCostHeading").Text, "Trace labels the cost column");
            Equal("$0.00", probe.TraceCost(SessionActivityFixture.FirstPrompt), "A sub-cent Trace cost rounds to cents");
            Equal("$0.00", probe.TraceCost(SessionActivityFixture.FirstReply), "Trace shows two decimal places even for zero");
            Check(probe.HasText("Read") && probe.HasText("Write") && probe.HasText("Other") && !probe.HasText("New input"),
                "Info breaks down context by recorded action");
            Equal("Startup context", probe.Control<TextBlock>("tokenKindLabel").Text, "Info shows startup context first");
            Equal("120", probe.Control<TextBlock>("tokenKindTotal").Text!.Split(' ')[0], "The first bar shows the session startup input");
            await probe.CheckContextTooltipsAsync(("Startup context", "first user prompt"), ("Read", "read files"),
                ("Write", "change files"), ("Other", "reasoning"));
            var firstPrompt = probe.Caption(SessionActivityFixture.FirstPrompt);
            Equal("1  " + SessionActivityFixture.FullPrompt.Replace("\n\n", " "), firstPrompt.Text,
                "The trace includes the number and later lines of the prompt");
            Equal("User prompt", probe.TraceRole(SessionActivityFixture.FirstPrompt), "The user icon has an accessible name");
            Equal("Agent reply", probe.TraceRole(SessionActivityFixture.FirstReply), "The agent icon has an accessible name");
            Check(!Equals(firstPrompt.Foreground, probe.Caption(SessionActivityFixture.FirstReply).Foreground),
                "Prompt text uses a distinct color");
            Equal(1, firstPrompt.MaxLines, "Unselected messages take one line");
            await probe.CheckCaptionTooltipAsync(firstPrompt, "1  " + SessionActivityFixture.FullPrompt);
            await idProbe.CheckSessionIdFeedback("SessionActivity.copySessionId");
            probe.CheckTraceLegend();
            Equal("≥180 Context", probe.MetricText("totalTokensAndCost"), "Info shows the total context");
            Check(!probe.HasControl("contextInfoIcon") &&
                  ToolTip.GetTip(probe.Control<TextBlock>("totalTokensAndCost")) is TextBlock { MaxLines: 0, Text: var definition } &&
                  definition!.Contains("new history"), "The Context total itself explains what Context counts");
            Check(!probe.HasControl("scopeMetrics"), "Details leaves the context and cost summary to Info");
            Equal("$0.00112 API cost", probe.MetricText("apiCost"), "Info rounds the total API cost to three significant digits");
            Check(!probe.HasText("Usage") && probe.HasText("Skills") && probe.HasText("MCP"), "Info keeps headings for the skill and server lists");
            Check(!probe.Control<TextBlock>("selectedContext").IsEffectivelyVisible && !probe.Control<TextBlock>("selectedTime").IsEffectivelyVisible &&
                  !probe.Control<TextBlock>("selectedCost").IsEffectivelyVisible,
                "Info hides selection values until a turn is selected");
            probe.CheckMetricColors();
            var headerHeight = probe.Control<Control>("infoSurface").Bounds.Height;
            await probe.Mode("Message");
            await probe.SelectTurn(SessionActivityFixture.FirstPrompt);
            Equal(3, probe.Caption(SessionActivityFixture.FirstPrompt).MaxLines, "One selected message can wrap to three lines");
            Equal(SessionActivityFixture.FullPrompt, probe.Control<TextBox>("messageText").Text, "Message shows the full text of the selected prompt");
            Equal("Selected API cost $0.00059", probe.MetricText("selectedCost"), "Info shows the selected prompt's API cost");
            probe.CheckInlineSelection("totalTokensAndCost", "selectedContext");
            probe.CheckInlineSelection("apiCost", "selectedCost");
            probe.CheckInlineSelection("duration", "selectedTime");
            Equal("70", probe.Control<TextBlock>("tokenKindSelection").Text, "The first prompt highlights its full startup input");
            Equal(headerHeight, probe.Control<Control>("infoSurface").Bounds.Height, "Selecting a turn preserves the height of Info");
            await probe.CaptureMaximizedAsync("session-activity-maximized-prompt");
            await probe.Mode("Tool Calls");
            Equal(2, probe.Control<ListBox>("calls").Items.Count, "The prompt scope includes its two technical batches");
            Check(probe.HasText("1.0.1  Get-Content 'docs/README.md'"), "Calls starts with the first API batch number and the recorded command");
            Check(probe.HasText("1.0.2  Get-Content 'C:/agents/tdd/SKILL.md'"), "A later API batch has a different number");
            await probe.Mode("Read order");
            await probe.Ready("docs/README.md");
            Check(!probe.HasText("src/Main.cs"), "The prompt scope ends before the recorded edit");
            await probe.SelectTurn(SessionActivityFixture.FirstReply);
            await probe.Ready("src/" + SessionActivityFixture.LongFileName);
            Check(!probe.HasText("docs/README.md"), "Read order stays open and shows files from the newly selected reply");
            await probe.Mode("Message");
            var message = probe.Control<TextBox>("messageText");
            Equal(SessionActivityFixture.FullReply, message.Text, "Selecting a reply opens its full text in Details");
            Check(message.IsReadOnly && message.AcceptsReturn, "The message is a selectable multiline field");
            await probe.Click(message);
            await c.KeyAsync(Key.A, RawInputModifiers.Control, probe.Window);
            await c.KeyAsync(Key.C, RawInputModifiers.Control, probe.Window);
            Equal(SessionActivityFixture.FullReply, await probe.Window.Clipboard!.TryGetTextAsync(), "The complete reply can be copied");
            await c.KeyAsync(Key.Home, RawInputModifiers.Control, probe.Window);
            await probe.CaptureMaximizedAsync("session-activity-maximized-message", 1.5);
            await c.KeyAsync(Key.Escape, target: probe.Window);
            await probe.Ready("Select one row in Trace to read its message.");
            await probe.SelectTurn(SessionActivityFixture.FirstReply);
            await probe.Click(probe.Control<Button>("expandAgent"));
            await probe.Ready(SessionActivityFixture.ChildCaption);
            Equal("$0.00", probe.TraceCost(SessionActivityFixture.ChildCaption), "Trace uses cents for linked agents too");
            await probe.Mode("Tool Calls");
            Equal(4, probe.Control<ListBox>("calls").Items.Count, "Selecting the spawning segment includes the linked agent's work");
            await probe.Mode("File tree");
            await probe.EnsureFolderOpen("src");
            await probe.Ready(SessionActivityFixture.LongFileName);
            Check(!probe.Control<CheckBox>("hideIgnored").IsEffectivelyVisible, "Ignore rules from outside the session project are not applied");
            probe.CheckFolderAlignment("src", "Main.cs");
            await probe.ToggleFolder("src", open: true);
            Check(!probe.HasText(SessionActivityFixture.LongFileName), "Clicking the triangle collapses a folder opened by default");
            await probe.ToggleFolder("src", open: false);
            await probe.Ready(SessionActivityFixture.LongFileName);
            await probe.ToggleFolder("src", open: true, onName: true);
            Check(!probe.HasText(SessionActivityFixture.LongFileName), "Clicking the folder name also collapses the folder");
            await probe.ToggleFolder("src", open: false, onName: true);
            await probe.Ready(SessionActivityFixture.LongFileName);
            probe.CheckWrappedName(SessionActivityFixture.LongFileName);
            await probe.CaptureMaximizedAsync("session-activity-file-tree");
            await probe.CaptureNarrowFileTreeAsync("src", "Main.cs");
            await probe.Mode("Read order");
            await probe.Ready("src/" + SessionActivityFixture.LongFileName);
            probe.CheckWrappedName(SessionActivityFixture.LongFileName);
            var editBatch = probe.FileBatchNumber("src/Main.cs");
            Equal("1.0.2", editBatch, "Read order displays a three-part batch number for the selected block's edit");
            await probe.CaptureMaximizedAsync("session-activity-read-order");
            await probe.Click(probe.Filter("Source"));
            Check(!probe.HasText(SessionActivityFixture.LongFileName), "The Source filter updates the read-order view");
            await probe.Mode("Tool Calls");
            Check(probe.HasText($"{editBatch}  File change"), "The edit keeps its Read order batch number in Calls");
            Check(probe.HasText($"{editBatch}  query-docs"), "Calls from the same API batch share the number after a visible reply");
            var edit = probe.Call("File");
            var query = probe.Call("query-docs");
            Equal("Write", AutomationProperties.GetHelpText(edit), "A file change is marked Write");
            Equal("Other", AutomationProperties.GetHelpText(query), "A call without file or shell actions is marked Other");
            Equal(Color.Parse("#F1F5FA"), probe.CallTextColor(edit), "A write uses the standard text color");
            Equal("—", probe.CallContext(edit), "Calls without a measured result do not show the issuing response's context");
            Equal("—", probe.CallContext(query), "A call without a recorded result does not show added context");
            probe.CheckSingleCallLine(edit);
            probe.CheckSingleCallLine(query);
            await probe.SelectTurn(SessionActivityFixture.SecondReply);
            Equal("2.1  " + SessionActivityFixture.SecondReply, probe.Caption(SessionActivityFixture.SecondReply).Text,
                "Reply numbering restarts under the next prompt");
            Equal(0, probe.Control<ListBox>("calls").Items.Count, "The final reply has an empty Calls tab");
            await probe.CaptureMaximizedAsync("session-activity-final-reply");
            await probe.SelectTurn(SessionActivityFixture.SecondPrompt);
            await probe.Ready("dotnet test");
            Equal("0", probe.Control<TextBlock>("tokenKindSelection").Text, "A later prompt includes no startup context of its own");
            Check(!probe.HasText("Failed") && probe.Control<Grid>("callRow").Background is ISolidColorBrush failure &&
                failure.Color == Color.Parse("#4B242C"), "The failed call has a red row and no status label");
            var call = probe.Control<Button>("call");
            Equal("—", probe.CallContext(call), "A result after the last measured response has no recorded input growth");
            Equal(Color.Parse("#F1F5FA"), probe.CallTextColor(call), "A failed call uses white text on the red row");
            Equal("Failed", AutomationProperties.GetItemStatus(call), "The failure status is still available to assistive technology");
            Equal("Execute", AutomationProperties.GetHelpText(call), "A failed shell run is still marked Execute");
            var window = probe.Window;
            var note = await FeedbackProbe.CommentAsync(c, window, call, window.Title + ": 2.0.1 dotnet test");
            Equal("SessionActivity.call", note.Target.Id, "A failed run can receive feedback");
            await c.ScreenshotAsync("session-activity-selected", window);
            window.WindowState = WindowState.Normal;
            window.Width = 560;
            window.SetScaleForTest(1.5);
            await c.SettleAsync();
            probe.CheckInlineSelection("totalTokensAndCost", "selectedContext");
            probe.CheckInlineSelection("apiCost", "selectedCost");
            probe.CheckInlineSelection("duration", "selectedTime");
            probe.CheckActionNumbers();
            await c.ScreenshotAsync("session-activity-narrow-150", window);
            await idProbe.CheckSessionId(session.Id, "SessionActivity.sessionIdValue");
        }),
        new("session-activity-call-actions-cost", "Read mixed actions and added context in Tool Calls", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            fixture.MixedCalls();
            await ChooseAsync(c, Key.F2, "Codex");
            await c.KeyAsync(Key.F3);
            var probe = new SessionActivityProbe(c);
            await probe.Ready(SessionActivityFixture.FirstPrompt);
            await probe.Mode("Tool Calls");
            Equal("Added context", probe.Control<TextBlock>("callContextHeading").Text, "Tool Calls has an added context column");
            var mixed = probe.Call("Get-Content");
            var caption = SessionActivityFixture.MixedCommand.ReplaceLineEndings(" ↵ ");
            Check(AutomationProperties.GetName(mixed)!.EndsWith(caption, StringComparison.Ordinal),
                "A multiline command shows the recorded operations on one line");
            Equal("Read, Write", AutomationProperties.GetHelpText(mixed), "All actions are announced");
            Equal("40", probe.CallContext(mixed), "A call shows the input growth after the model receives its result");
            var shortCall = probe.Call("Write-Output");
            Equal("5", probe.CallContext(shortCall), "A later call shows only the input growth its own result caused");
            await probe.CheckCallChartsAsync(mixed, shortCall);
            var unavailable = probe.CallField<Control>(probe.Call("query-docs"), "callContext");
            Equal("Added context unavailable", AutomationProperties.GetName(unavailable), "Missing context has an accessible description");
            probe.CheckSingleCallLine(mixed);
            await probe.CaptureMaximizedAsync("session-activity-calls");
            var dialog = await probe.OpenCall(mixed);
            Equal(caption, InspectorProbe.ToolCallField(dialog, "toolCallCaption"), "The dialog and Calls use the same command caption");
            Equal("Input 100  ·  Uncached 60  ·  Cache read 40  ·  Cache write 0\nOutput 10  ·  Reasoning within output 3",
                InspectorProbe.ToolCallField(dialog, "toolCallUsage"), "The dialog shows the Codex response's input, cache, output and reasoning tokens");
            Equal(SessionActivityFixture.MixedCommand, InspectorProbe.ToolCallPayload(dialog, "Input").Text,
                "Input keeps the command's original line break");
            await InspectorProbe.OpenToolCallTab(c, dialog, "Files");
            InspectorProbe.CheckToolCallFiles(dialog, ("Read full", "docs/Guide.md"), ("Write full", "notes.txt"), ("Path only", "tools/check.ps1"));
            await c.ScreenshotAsync("session-activity-tool-files", dialog);
            dialog.SetScaleForTest(1.5);
            dialog.Width = dialog.MinWidth;
            await c.ScreenshotAsync("session-activity-tool-files-narrow-150", dialog);
            var filePath = FeedbackProbe.Text(dialog, "docs/Guide.md");
            var note = await FeedbackProbe.CommentAsync(c, dialog, filePath, "Tool call: docs/Guide.md", new(0.05, 0.5));
            Equal("SessionInspector.toolCallFilePath", note.Target.Id, "A file path in the Files tab can receive feedback");
            await c.KeyAsync(Key.Escape, target: dialog);
            await WorkspaceProbe.WaitAsync(() => !dialog.IsVisible);
            probe.Window.WindowState = WindowState.Normal;
            probe.Window.Width = 560;
            probe.Window.SetScaleForTest(1.5);
            await c.ScreenshotAsync("session-activity-calls-narrow-150", probe.Window);
            var context = probe.CallField<Control>(probe.Call("Get-Content"), "callContext");
            Check(context.Bounds.Width > 0, "The context fits in the narrow layout");
            probe.CheckSingleCallLine(probe.Call("Get-Content"));
        }),
        new("session-activity-result-context", "Attribute new input to the calls that returned results", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            var session = fixture.ToolResults();
            var report = await fixture.Read(session);
            Equal(4629m, report.Totals.ContextTokensAdded, "Result attribution preserves the session context total");
            var images = report.Trace.Calls.Where(call => call.RecordType == "Image view").ToArray();
            Equal(2, images.Length, "The transcript shows two view calls in the same execution request");
            foreach (var image in images)
                Equal(new SessionToolResultContext(2203.5m, 2), report.ToolResults[image], "Both images share the receiving request's 4,407 new input tokens");

            await ChooseAsync(c, Key.F2, "Codex");
            await c.KeyAsync(Key.F3);
            var probe = new SessionActivityProbe(c);
            await probe.Ready(SessionActivityFixture.FirstPrompt);
            await probe.Mode("Tool Calls");
            probe.CheckImageResultContext("≈2.2K");
            Equal("5", probe.CallContext(probe.Call("sleep")), "Sleep shows the growth from its own result");
            Equal("30", probe.CallContext(probe.Call("wait")), "Wait shows new input from the background result it returned");
            Equal("20", probe.CallContext(probe.Call("write_stdin")), "A poll shows the growth from the output it collected");
            await probe.CaptureMaximizedAsync("session-activity-result-context");
        }),
        new("session-activity-trace-context-chart", "Show added context by action in Trace", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            var report = await fixture.Read(fixture.TraceChart());
            var totals = report.Totals;
            var split = totals.ContextByAction;
            Check(split.Read >= 75 && split.Write >= 75 && split.Other >= 150,
                "Run results contribute to Other and read and write results keep their own categories");
            Equal(totals.ContextTokensAdded, split.Total + totals.StartupContextTokens, "The chart accounts for the complete context");
            var plain = report.Timeline.Single(row => row.Caption == SessionActivityFixture.ReplyWithoutTools);
            Check(report.Measure(plain.Responses) is { ToolCalls: 0, AddedInputTokens: 0, ModelOutputTokens: 2 },
                "The reply without tools adds only its two output tokens, including reasoning");

            await ChooseAsync(c, Key.F2, "Codex");
            await c.KeyAsync(Key.F3);
            var probe = new SessionActivityProbe(c);
            await probe.Ready(SessionActivityFixture.FirstPrompt);
            await probe.CheckTraceChart(SessionActivityFixture.FirstPrompt, SessionActivityFixture.FailedToolReply,
                SessionActivityFixture.ReplyWithoutTools, SessionActivityFixture.ReplyWithoutUsage);
            probe.Window.WindowState = WindowState.Normal;
            probe.Window.Width = 560;
            probe.Window.SetScaleForTest(1.5);
            await c.ScreenshotAsync("session-activity-trace-context-narrow-150", probe.Window);
        }),
        new("session-activity-tool-calls", "Read Claude call summaries and open formatted inputs beside Details", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            fixture.Claude();
            await ChooseAsync(c, Key.F2, "Claude Code");
            await c.KeyAsync(Key.F3);
            var probe = new SessionActivityProbe(c);
            await probe.Ready(SessionActivityFixture.FirstPrompt);
            await probe.SelectTurn(SessionActivityFixture.FirstPrompt);
            await probe.Mode("Tool Calls");
            Check(probe.HasText("Read  ·  docs/Guide.md"), "A Claude Read row shows its file path");
            Equal(Color.Parse("#F1F5FA"), probe.CallTextColor(probe.Call("Read")), "A read uses the standard text color");
            Check(probe.HasText("Grep  ·  " + SessionActivityFixture.SearchPattern + "  ·  src  ·  *.cs"),
                "A Claude Grep row shows its pattern, path and glob");
            Equal("1.0.1 CustomSearch", AutomationProperties.GetName(probe.Call("CustomSearch")),
                "A tool without a summary shows its name once");

            var grep = probe.Call("Grep");
            var dialog = await probe.OpenCall(grep);
            InspectorProbe.CheckToolCallTabs(dialog);
            Equal("Input 100  ·  Uncached 20  ·  Cache read 0  ·  Cache write 80 [80 (5m)]\nOutput 10  ·  Reasoning within output unavailable",
                InspectorProbe.ToolCallField(dialog, "toolCallUsage"), "Every call in the Claude response can show the full usage and cache write duration");
            Equal("Grep  ·  " + SessionActivityFixture.SearchPattern + "  ·  src  ·  *.cs",
                InspectorProbe.ToolCallField(dialog, "toolCallCaption"), "The dialog shows the tool name and its useful arguments");
            var tabs = dialog.GetVisualDescendants().OfType<TabControl>().Single();
            Equal("Input", ((TabItem)tabs.SelectedItem!).Header, "The dialog opens on Input even when Output exists");
            var input = InspectorProbe.ToolCallPayload(dialog, "Input");
            Equal("{\n  \"pattern\": \"" + SessionActivityFixture.SearchPattern + "\",\n  \"path\": \"src\",\n  \"glob\": \"*.cs\"\n}",
                input.Text?.ReplaceLineEndings("\n"), "JSON objects open as indented, selectable text");
            Equal(WindowStartupLocation.Manual, dialog.WindowStartupLocation, "The dialog uses a position beside the owner's Details pane");
            Check(dialog.Width > 820 && dialog.Height > 550 && dialog.Position.X < grep.PointToScreen(default).X,
                "The dialog opens larger and to the left of the selected call");
            await c.ScreenshotAsync("session-activity-tool-input", dialog);
            await c.ClickAsync(tabs.Items.OfType<TabItem>().Single(tab => Equals(tab.Header, "Output")), target: dialog);
            Equal("src/Settings.cs", InspectorProbe.ToolCallPayload(dialog, "Output").Text, "Output keeps the recorded result");
            await c.KeyAsync(Key.Escape, target: dialog);
            await WorkspaceProbe.WaitAsync(() => !dialog.IsVisible);

            var raw = await probe.OpenCall(probe.Call("CustomSearch"));
            Equal(SessionActivityFixture.RawToolInput, InspectorProbe.ToolCallPayload(raw, "Input").Text,
                "Input that starts with a brace but does not parse as JSON stays unchanged");
            raw.SetScaleForTest(1.5);
            raw.Width = raw.MinWidth;
            await c.ScreenshotAsync("session-activity-tool-input-narrow-150", raw);
            await InspectorProbe.OpenToolCallTab(c, raw, "Files");
            Equal("No files recognized.", FeedbackProbe.Control<TextBlock>(raw, "SessionInspector.toolCallFilesEmpty").Text,
                "A call without recognized file actions explains the empty tab");
            await c.KeyAsync(Key.Escape, target: raw);
        }),
        new("session-activity-file-actions", "Browse, filter, open and locate files recorded in a session", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            var session = fixture.Codex("settings.json", "src/nested/Nested.cs", "tests/MainTests.cs");
            fixture.AppendRead(session, 2006, "docs/README.md");
            var path = await fixture.LocalFilesAsync();
            await ChooseAsync(c, Key.F2, "Codex");
            await c.KeyAsync(Key.F3);
            var probe = new SessionActivityProbe(c);
            // The order check compares all realized rows at once.
            probe.Window.WindowState = WindowState.Normal;
            probe.Window.Width = 1920;
            probe.Window.Height = 1080;
            await c.SettleAsync();
            await probe.Ready(SessionActivityFixture.FirstPrompt);
            var hideIgnored = probe.Control<CheckBox>("hideIgnored");
            await WorkspaceProbe.WaitAsync(() => hideIgnored.IsEffectivelyVisible);
            await probe.CheckRepositorySummaryAsync("repo  ·  2 files read · 4 files written");
            await probe.EnsureFolderOpen("src");
            await probe.CheckRepositorySummaryAsync("repo  ·  2 files read · 4 files written");
            await probe.Ready(SessionActivityFixture.LongFileName);
            var filters = probe.Control<WrapPanel>("fileFilters").Children.OfType<ToggleButton>();
            Equal("Docs,Source,Tests,Other,Hide ignored", string.Join(',', filters.Select(filter => filter.Content)),
                "The file filters and ignore checkbox appear in the requested order");
            probe.CheckFileNamesInOrder("docs", "src", "nested", "Main.cs", "tests", "settings.json");
            await probe.CheckFileAppearance("src", folder: true);
            await probe.CheckFileAppearance("Main.cs");
            Equal(Color.Parse("#C3ABF5"), probe.FileColor("Main.cs"), "C# files use the main panels' source type color");
            Equal(Color.Parse("#8DD3E8"), probe.FileColor("README.md"), "Markdown uses the main panels' text type color");
            Equal(Color.Parse("#7B8DA5"), probe.FileColor(SessionActivityFixture.LongFileName), "Ignored files are gray in File tree");
            foreach (var kind in new[] { "Docs", "Source", "Tests", "Other" })
                Check(probe.FilterHasCheck(kind), "Each active filter shows a check");

            var tests = probe.Filter("Tests");
            var activeBackground = probe.FilterBackground("Tests");
            await probe.Click(tests);
            Check(!probe.FilterHasCheck("Tests") && !probe.HasText("MainTests.cs"), "Turning off Tests removes its check and files");
            Check(activeBackground != probe.FilterBackground("Tests"), "Inactive filters have a different background");
            Equal(Color.Parse("#84CFB5"), probe.FilterColor("Tests"), "Inactive filter labels keep their category color");
            await probe.CaptureMaximizedAsync("session-activity-file-filters");
            await probe.Mode("Read order");
            await probe.Ready(SessionActivityFixture.LongFileName);
            Check(!probe.FilterHasCheck("Tests") && !probe.HasText("MainTests.cs"), "Read order shares the filter state");
            tests.Focus();
            await c.KeyAsync(Key.Space, target: probe.Window);
            await probe.Ready("MainTests.cs");
            Check(probe.FilterHasCheck("Tests"), "Space turns a focused filter back on");
            Equal(probe.FileColor("src/Main.cs"), probe.FileColor("tests/MainTests.cs"), "C# test files use the same type color");
            Equal(Color.Parse("#7B8DA5"), probe.FileColor(SessionActivityFixture.LongFileName), "Ignored files are gray in Read order");
            var settingsPath = Path.Combine(c.FixturePath, "inspector-file-types.json");
            await File.WriteAllTextAsync(settingsPath, """
                {"rules":[{"name":"custom","color":"#91E0A1","extensions":[".cs"],"fileNames":[]}]}
                """);
            c.Window.FileTypeSettingsPath = settingsPath;
            await c.Window.ReloadFileTypesAsync();
            await probe.Ready("src/Main.cs");
            Equal(Color.Parse("#91E0A1"), probe.FileColor("src/Main.cs"), "Reloading panel colors recolors the open Read order view");
            var icon = await probe.CheckFileAppearance("src/Main.cs");
            var note = await FeedbackProbe.CommentAsync(c, probe.Window, icon, probe.Window.Title + ": src/Main.cs");
            Equal("SessionActivity.fileIcon", note.Target.Id, "The file icon in Read order can receive feedback");
            await probe.Click(hideIgnored);
            Check(!probe.HasText(SessionActivityFixture.LongFileName), "The ignore filter hides a path even if the file no longer exists");
            await probe.Mode("File tree");
            Check(hideIgnored.IsChecked == true && !probe.HasText(SessionActivityFixture.LongFileName), "File tree shares the ignore option");
            await probe.EnsureFolderOpen("src");
            Equal(Color.Parse("#91E0A1"), probe.FileColor("Main.cs"), "File tree uses the same custom file color");
            await probe.CheckRepositorySummaryAsync("repo  ·  1 file read · 4 files written");
            await probe.Click(hideIgnored);
            await probe.Ready(SessionActivityFixture.LongFileName);
            await probe.Mode("Read order");
            await probe.Click(hideIgnored);
            var file = probe.FileName("src/Main.cs");
            Equal("1.0.2", probe.FileBatchNumber("src/Main.cs"), "Read order labels a file that was only written");
            await probe.Click(file);
            await c.KeyAsync(Key.F3, target: probe.Window);
            await WorkspaceProbe.WaitAsync(() => c.Window.Viewer != null);
            Check(c.Window.Viewer!.Title!.Contains("Main.cs"), "F3 opens the shared viewer for the local file");
            c.Window.Viewer.Close();
            var menu = await probe.OpenFileMenu("src/Main.cs");
            Equal("Open,Locate in left panel,Locate in right panel", string.Join(',', menu.Items.OfType<MenuItem>().Select(item => item.Header)),
                "The right-click menu shows the three file actions");
            menu.Close();
            await probe.Click(probe.FileName("src/Main.cs"));
            await c.KeyAsync(Key.Left, RawInputModifiers.Control, probe.Window);
            await WorkspaceProbe.WaitAsync(() => c.Window.Left.Current?.Entry.FullPath == path);
            Equal(c.Window.Left, c.Window.ActivePanel, "Ctrl+Left activates the left panel");
            await probe.Click(probe.FileName("src/Main.cs"));
            await c.KeyAsync(Key.Right, RawInputModifiers.Control, probe.Window);
            await WorkspaceProbe.WaitAsync(() => c.Window.Right.Current?.Entry.FullPath == path);
            Equal(c.Window.Right, c.Window.ActivePanel, "Ctrl+Right activates the right panel");
        }),
        new("session-activity-file-context", "Compare added context by file and open folders with substantial reads", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            var report = await fixture.Read(fixture.FileContext());
            var first = report.Timeline.Single(row => row.Caption == SessionActivityFixture.FirstPrompt);
            var files = SessionActivityFiles.For(report.Trace, first.Responses, report.CallContext);
            var a = files.Single(file => file.Path == "src/major/A.cs");
            var b = files.Single(file => file.Path == "src/major/B.cs");
            Equal(a.Context.Read, b.Context.Read, "Files with no separate token counts split the call's read context evenly");
            Equal(10_000m, a.Context.Read, "The file share includes recorded input growth up to the full-width threshold");
            Equal(report.Measure(first.Responses).ContextByAction.Read, files.Sum(file => file.Context.Read),
                "The file bars use the same read context as Trace");
            Equal(report.Measure(first.Responses).ContextByAction.Write, files.Sum(file => file.Context.Write),
                "The file bars use the same write context as Trace");
            Check(!SessionActivityFiles.OpenFolderByDefault(10, 100) && SessionActivityFiles.OpenFolderByDefault(11, 100),
                "Only a read share above ten percent opens a folder by default");

            await ChooseAsync(c, Key.F2, "Codex");
            await c.KeyAsync(Key.F3);
            var probe = new SessionActivityProbe(c);
            await probe.Ready(SessionActivityFixture.FirstPrompt);
            await probe.SelectTurn(SessionActivityFixture.FirstPrompt);
            await probe.Ready("A.cs");
            probe.CheckFileNamesInOrder("docs", "src", "major", "A.cs", "B.cs", "minor", "writer");
            Check(!probe.HasText("C.cs") && !probe.HasText("Tiny.md") && !probe.HasText("Only.cs"),
                "Deep folders with heavy reads open, while small reads and write-only folders stay closed");
            Equal(probe.FileContext("A.cs"), probe.FileContext("B.cs"), "Both files show the same added context");
            Check(probe.FileContext("major")!.Contains("added context tokens") &&
                  probe.FileContext("major") != probe.FileContext("A.cs"), "The folder chart sums the context of its files");
            await probe.CheckFileBarsAsync("A.cs", "minor", "writer", "session-activity-file-tree-bars");
            await probe.CheckTallFileBarAsync("major", read: true, remainingHeightShare: 0.5, "session-activity-file-tree-tall-bars");
            await probe.ToggleFolder("docs", open: false);
            await probe.Ready("Tiny.md");
            await probe.Mode("Read order");
            probe.CheckFileNamesInOrder("src/minor/C.cs", "src/major/A.cs", "docs/Tiny.md", "writer/Only.cs");
            Equal(probe.FileContext("src/major/A.cs"), probe.FileContext("src/major/B.cs"), "Read order shows the same token shares");
            await probe.CheckFileBarsAsync("src/major/A.cs", "src/minor/C.cs", "writer/Only.cs", "session-activity-read-order-bars");
            await probe.Mode("File tree");
            Check(probe.HasText("Tiny.md"), "A manual expansion survives a tab change");
            await probe.SelectTurn(SessionActivityFixture.SecondPrompt);
            await probe.Ready("Tiny.md");
            Check(!probe.HasText("A.cs"), "The default expansion follows the newly selected part of the session");
            await probe.Mode("Read order");
            probe.Window.WindowState = WindowState.Normal;
            probe.Window.Width = 560;
            probe.Window.Height = 1040;
            await c.SettleAsync();
            var longWritePath = "writer/" + SessionActivityFixture.LongFileName;
            probe.CheckWrappedName(longWritePath);
            await probe.CheckTallFileBarAsync(longWritePath, read: false, remainingHeightShare: 0.25, "session-activity-read-order-tall-bars");
        }),
        new("session-activity-file-diagnostics", "Show only files actually read when PowerShell reports an error", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            var report = await fixture.Read(fixture.PowerShellReadDiagnostics());
            Check(report.Trace.Calls is { Count: 3 } && report.Trace.Calls.All(call => call.Failed),
                "The inspector keeps all three failed commands");
            Equal("docs/{draft}.md", SessionActivityFiles.For(report.Trace, report.Responses).Single().Path,
                "Only the command that returned file contents contributes a file");

            await ChooseAsync(c, Key.F2, "Codex");
            await c.KeyAsync(Key.F3);
            var probe = new SessionActivityProbe(c);
            await probe.Ready(SessionActivityFixture.FirstPrompt);
            await probe.Mode("Read order");
            await probe.Ready("docs/{draft}.md");
            Equal(1, probe.Control<ListBox>("fileRows").Items.Count, "Read order omits the paths from diagnostic-only calls");
            await probe.Mode("Tool Calls");
            Equal(3, probe.Control<ListBox>("calls").Items.Count, "Tool Calls still shows the failures");
        }),
        new("session-activity-file-error-toast", "Show an error beside the file and dismiss it on the next action", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            fixture.Codex();
            await ChooseAsync(c, Key.F2, "Codex");
            await c.KeyAsync(Key.F3);
            var probe = new SessionActivityProbe(c);
            await probe.Ready("src");
            await probe.EnsureFolderOpen("src");
            await probe.EnsureFolderOpen("docs");
            await probe.Ready("Main.cs");

            await probe.Click(probe.FileName("Main.cs"));
            await c.KeyAsync(Key.F3, target: probe.Window);
            probe.CheckFileError("src/Main.cs");
            await c.ScreenshotAsync("session-activity-file-error-toast", probe.Window);

            await probe.Click(probe.FileName("README.md"));
            Check(!probe.HasText("Unavailable"), "Selecting another file dismisses the error");
            Equal("Main.cs", probe.FileName("Main.cs").Text, "Dismissing the error restores the short tree label");
            await c.KeyAsync(Key.F3, target: probe.Window);
            probe.CheckFileError("docs/README.md");

            await probe.Mode("Read order");
            Check(!probe.HasText("Unavailable"), "Switching tabs dismisses the error");
            await probe.Ready(SessionActivityFixture.LongFileName);
            var path = "src/" + SessionActivityFixture.LongFileName;
            await probe.Click(probe.FileName(path));
            await c.KeyAsync(Key.Right, RawInputModifiers.Control, probe.Window);
            probe.CheckFileError(path, wrapped: true);
            await probe.Click(probe.Filter("Docs"));
            Check(!probe.HasText("Unavailable"), "Changing a filter dismisses the error");
            await probe.Click(probe.Filter("Docs"));

            probe.Window.WindowState = WindowState.Normal;
            probe.Window.SetScaleForTest(1.5);
            probe.Window.Width = 900;
            await c.SettleAsync();
            await probe.PutFileAtViewportBottom(path);
            var file = probe.FileName(path);
            await probe.Click(file);
            await c.KeyAsync(Key.Right, RawInputModifiers.Control, probe.Window);
            probe.CheckFileError(path, wrapped: true);
            probe.CheckFileErrorInViewport();
            probe.CheckWrappedName(path);
            await c.ScreenshotAsync("session-activity-file-error-toast-150", probe.Window);
            await WorkspaceProbe.WaitAsync(() => !probe.HasText("Unavailable"));
            Equal(path, file.Text, "The path remains visible after the error times out");
        }),
        new("session-activity-refresh", "Refresh the inspector through F5 and the title bar", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            var session = fixture.Codex();
            await ChooseAsync(c, Key.F2, "Codex");
            await c.KeyAsync(Key.F3);
            var probe = new SessionActivityProbe(c);
            await probe.Ready(SessionActivityFixture.FirstPrompt);
            var priorCost = probe.MetricText("apiCost");
            var refresh = probe.Control<Button>("refresh");
            await WorkspaceProbe.WaitAsync(() => refresh.IsEnabled);

            fixture.AppendRead(session, 2010, "docs/AfterF5.md", "First refresh");
            await c.KeyAsync(Key.F5, target: probe.Window);
            await probe.Ready("First refresh");
            await probe.Ready("AfterF5.md");
            Check(probe.MetricText("apiCost") != priorCost, "F5 updates Info as well as Trace and File tree");
            await probe.SelectTurn("First refresh");
            await probe.Mode("Message");
            await probe.Ready("3  User prompt");
            await WorkspaceProbe.WaitAsync(() => refresh.IsEnabled);

            fixture.AppendRead(session, 2020, "docs/AfterClick.md", "Second refresh");
            await probe.Click(refresh);
            await probe.Ready("Second refresh");
            Equal("First refresh", probe.Control<TextBox>("messageText").Text, "Reload keeps the selected message and Details tab");
            await probe.Mode("File tree");
            await c.KeyAsync(Key.Escape, target: probe.Window);
            await probe.Ready("AfterClick.md");
        }),
        new("session-activity-metric-format", "Format compact metrics with a decimal point in a comma-decimal locale", async c =>
        {
            var culture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
                using var fixture = new SessionActivityFixture(c);
                var session = fixture.Codex();
                fixture.WriteMetricUsage(session, 7_544);
                await ChooseAsync(c, Key.F2, "Codex");
                await c.KeyAsync(Key.F3);
                var probe = new SessionActivityProbe(c);
                await probe.Ready(SessionActivityFixture.FirstPrompt);
                Equal("7.55K Context", probe.MetricText("totalTokensAndCost"), "A one-digit context amount uses a decimal point");
                Equal("$0.019 API cost", probe.MetricText("apiCost"), "A small API cost keeps its significant digits");
                Equal("$0.02", probe.TraceCost(SessionActivityFixture.FirstPrompt), "Trace rounds API cost to cents and uses a decimal point");

                var refresh = probe.Control<Button>("refresh");
                foreach (var (input, expected) in new[] { (34_290, "34K Context"), (999_490, "1M Context") })
                {
                    await WorkspaceProbe.WaitAsync(() => refresh.IsEnabled);
                    fixture.WriteMetricUsage(session, input);
                    await c.KeyAsync(Key.F5, target: probe.Window);
                    await WorkspaceProbe.WaitAsync(() => probe.MetricText("totalTokensAndCost") == expected);
                }
            }
            finally { CultureInfo.CurrentCulture = culture; }
        }),
        new("session-activity-trace-drag", "Select and shrink a contiguous trace range by dragging", async c =>
        {
            using var fixture = new SessionActivityFixture(c);
            fixture.Codex();
            await ChooseAsync(c, Key.F2, "Codex");
            await c.KeyAsync(Key.F3);
            var probe = new SessionActivityProbe(c);
            await probe.Ready(SessionActivityFixture.SecondPrompt);
            var turns = probe.Control<ListBox>("turns");
            await probe.DragTurns(SessionActivityFixture.FirstReply, SessionActivityFixture.SecondPrompt);
            Equal(3, turns.SelectedItems!.Count, "The drag selects the intermediate reply and skips the non-selectable waiting row");
            Equal(1, probe.Caption(SessionActivityFixture.FirstReply).MaxLines, "Multiple selected messages take one line each");
            await probe.DragTurns(SessionActivityFixture.NextReply, SessionActivityFixture.FirstReply);
            Equal(2, turns.SelectedItems.Count, "Dragging upward selects the shorter range");
        })
    ];
}
