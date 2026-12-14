// @tests agent-session-overview, agent-session-turns-spending, agent-session-file-spending, agent-session-orientation, agent-session-file-actions, agent-session-failures, recognize-file-types, file-icons
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Shared.Ui;
using Xcmd.Infrastructure.SessionInspection;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Infrastructure;

internal sealed class SessionActivityFixture(ProbeContext context) : IDisposable
{
    private bool hasRepository;
    internal const string FirstPrompt = "Inspect the recorded project";
    internal const string FullPrompt = FirstPrompt + "\n\nRead the project guide and the development instructions. Then check which files the agent changes and keep the path of the first file it reads.";
    internal const string FirstReply = "I read the project guide and loaded the TDD instructions.";
    internal const string FullReply = FirstReply + "\n\nI will update the entry point and ask a second agent to inspect the related source file. The next step is to run the test suite.";
    internal const string NextReply = "The source update is ready for verification.";
    internal const string SecondPrompt = "Run the checks again";
    internal const string SecondReply = "The test suite reported a failure.";
    internal const string ChildCaption = "Read the child file";
    internal const string LongFileName = "SessionInspectorRecordsUserPromptsAndAssistantRepliesAndKeepsTheCompleteFileNameVisibleInTheActivityTree.cs";
    internal const string SearchPattern = "SaveSettings|LoadSettings";
    internal const string RawToolInput = "{search files for settings}";
    internal const string FailedToolReply = "Check the external service";
    internal const string ReplyWithoutTools = "The check is complete.";
    internal const string ReplyWithoutUsage = "No further checks were needed.";
    internal const string PromptWithoutReply = "Check once more";
    internal const string MixedCommand = "Get-Content 'docs/Guide.md'\nSet-Content 'notes.txt' 'reviewed'\n./tools/check.ps1";

    internal AgentSession Codex(params string[] editedFiles)
    {
        var path = Path.Combine(context.FixturePath, "activity.jsonl");
        var changes = new Dictionary<string, object>
        {
            ["src/Main.cs"] = new { type = "update", unified_diff = "+class Main {}" }
        };
        foreach (var file in editedFiles)
            changes.Add(file, new
            {
                type = "update",
                unified_diff = "+Edited"
            });
        var child = Guid.NewGuid();
        var children = Path.Combine(context.FixturePath, "sessions");
        Directory.CreateDirectory(children);
        File.WriteAllLines(Path.Combine(children, child.ToString("D") + ".jsonl"), [
            Meta(0),
            Message(10, "assistant", ChildCaption),
            Command(11, $"Get-Content 'src/{LongFileName}'", "class Child {}", 0),
            Usage(12, "child-response", 50)
        ]);
        File.WriteAllLines(path, [
            Meta(0), Message(1, "user", FullPrompt),
            Item(1, new { type = "UserMessage", content = FullPrompt }),
            Row(2, "response_item", new { type = "reasoning" }),
            Command(3, "Get-Content 'docs/README.md'", "# Project guide", 0),
            Usage(3, "orientation", 70),
            Row(4, "response_item", new { type = "reasoning" }),
            Command(4, "Get-Content 'C:/agents/tdd/SKILL.md'", "# Test-driven development", 0),
            Message(5, "assistant", FullReply),
            Row(5, "event_msg", new { type = "agent_message", message = FullReply }),
            Item(5, new { type = "AgentMessage", content = FullReply }),
            Item(5, new { type = "FileChange", id = "edit", status = "completed", changes }),
            Item(6, new { type = "McpToolCall", id = "docs", server = "context7", tool = "query-docs", status = "completed" }),
            Item(7, new { type = "CollabAgentToolCall", id = "spawn", tool = "spawnAgent", receiver_thread_ids = new[] { child }, status = "completed" }),
            Message(8, "assistant", NextReply), Usage(8, "overview", 100, 60), Usage(9, "overview", 100, 60),
            Message(2000, "user", SecondPrompt),
            Row(2001, "response_item", new { type = "reasoning" }),
            Row(2002, "response_item", new
            {
                type = "function_call", name = "exec_command", call_id = "late-test", arguments = JsonSerializer.Serialize(new { cmd = "dotnet test" })
            }),
            Message(2003, "assistant", SecondReply), Usage(2004, "checks", 40),
            Command(2005, "dotnet test", "One scenario failed.", 1, "late-test")
        ]);
        var session = context.AgentSessions.AddCodexSession("Review recorded activity", context.LeftPath, DateTimeOffset.UtcNow)
            with
        {
            TranscriptPath = path
        };
        context.AgentSessions.ActivityReader = (_, token) => Reader().ReadActivityAsync(session, token);
        return session;
    }

    internal AgentSession Claude()
    {
        var path = Path.Combine(context.FixturePath, "claude-activity.jsonl");
        var session = context.AgentSessions.Claude with
        {
            Directory = context.LeftPath,
            ProjectDirectory = context.LeftPath,
            TranscriptPath = path
        };
        var children = Path.Combine(context.FixturePath, session.Id.ToString("D"), "subagents");
        Directory.CreateDirectory(children);
        File.WriteAllLines(Path.Combine(children, "agent-child.jsonl"), [
            ClaudeRecord(5, "assistant", new { id = "nested", content = "Child notes", model = "claude-opus-4-5" })
        ]);
        File.WriteAllLines(path, [
            ClaudeRecord(1, "user", new { content = FirstPrompt }),
            ClaudeRecord(2, "assistant", new
            {
                id = "main", model = "claude-opus-4-5", usage = new { input_tokens = 20, output_tokens = 10, cache_creation_input_tokens = 80, cache_creation = new { ephemeral_5m_input_tokens = 80 } },
                content = new object[]
                {
                    new { type = "tool_use", id = "read", name = "Read", input = new { file_path = "docs/Guide.md" } },
                    new { type = "tool_use", id = "skill", name = "Skill", input = new { skill = "review" } },
                    new { type = "tool_use", id = "mcp", name = "mcp__github__search", input = new { } },
                    new { type = "tool_use", id = "grep", name = "Grep", input = new { pattern = SearchPattern, path = "src", glob = "*.cs" } },
                    new { type = "tool_use", id = "raw", name = "CustomSearch", input = RawToolInput },
                    new { type = "tool_use", id = "child", name = "Agent", input = new { } }
                }
            }),
            ClaudeResult(3, "read", "Project guide"), ClaudeResult(4, "skill", "Skill instructions"),
            ClaudeResult(5, "grep", "src/Settings.cs"), ClaudeResult(5, "raw", "Search results"),
            ClaudeResult(6, "mcp", "Search results"), ClaudeResult(7, "child", "Finished", new { agentId = "child" }),
            ClaudeRecord(8, "assistant", new
            {
                id = "follow-up",
                model = "claude-opus-4-5",
                usage = new { input_tokens = 15, cache_read_input_tokens = 100, output_tokens = 5 },
                content = "I read the guide and the linked agent has finished."
            })
        ]);
        context.AgentSessions.ActivityReader = (_, token) => Reader().ReadActivityAsync(session, token);
        return session;
    }

    /// <summary>
    /// A Codex session with a forked agent and a compaction. The fork's file repeats the parent's first records,
    /// and only the spawn event links the call to the fork's thread.
    /// </summary>
    internal AgentSession CodexHistories()
    {
        var path = Path.Combine(context.FixturePath, "histories.jsonl");
        var child = Guid.NewGuid();
        var children = Path.Combine(context.FixturePath, "sessions");
        Directory.CreateDirectory(children);
        File.WriteAllLines(Path.Combine(children, child.ToString("D") + ".jsonl"), [
            Row(3, "session_meta", new { cwd = context.LeftPath, model = "gpt-5.4", forked_from_id = Guid.NewGuid(), subagent_history_start_ordinal = 3 }),
            Message(1, "user", FirstPrompt),
            Command(1, "Get-Content 'docs/Copied.md'", "Parent read", 0),
            Message(4, "assistant", ChildCaption),
            Usage(4, "fork-first", 145),
            Usage(5, "fork-next", 160)
        ]);
        File.WriteAllLines(path, [
            Meta(0), Message(1, "user", FirstPrompt),
            Usage(2, "first", 100),
            Command(2, "Get-Content 'docs/Copied.md'", "Parent read", 0),
            Row(3, "response_item", new
            {
                type = "function_call", name = "spawn_agent", call_id = "spawn", arguments = JsonSerializer.Serialize(new { task_name = "review" })
            }),
            Usage(3, "spawn", 130),
            Item(3, new { type = "SubAgentActivity", id = "spawn", kind = "started", agent_thread_id = child, agent_path = "/root/review" }),
            Row(3, "response_item", new { type = "function_call_output", call_id = "spawn", output = "{\"task_name\":\"/root/review\"}" }),
            Row(6, "compacted", new { message = "Summary of the earlier work" }),
            Usage(7, "after-compaction", 50),
            Usage(8, "later", 70)
        ]);
        var session = context.AgentSessions.AddCodexSession("Review compacted work", context.LeftPath, DateTimeOffset.UtcNow) with
        {
            TranscriptPath = path
        };
        context.AgentSessions.ActivityReader = (_, token) => Reader().ReadActivityAsync(session, token);
        return session;
    }

    /// <summary>A Claude session with a fork and a compaction. The fork's file starts with a copy of the spawning response.</summary>
    internal AgentSession ClaudeHistories()
    {
        var path = Path.Combine(context.FixturePath, "claude-histories.jsonl");
        var session = context.AgentSessions.Claude with
        {
            Directory = context.LeftPath,
            ProjectDirectory = context.LeftPath,
            TranscriptPath = path
        };
        var children = Path.Combine(context.FixturePath, session.Id.ToString("D"), "subagents");
        Directory.CreateDirectory(children);
        var spawn = ClaudeRecord(2, "assistant", new
        {
            id = "spawn",
            model = "claude-opus-4-5",
            usage = new
            {
                input_tokens = 100,
                output_tokens = 10
            },
            content = new[] { new { type = "tool_use", id = "fork", name = "Agent", input = new { subagent_type = "fork" } } }
        });
        File.WriteAllText(Path.Combine(children, "agent-forked.meta.json"),
            JsonSerializer.Serialize(new
            {
                agentType = "fork",
                isFork = true,
                toolUseId = "fork"
            }));
        File.WriteAllLines(Path.Combine(children, "agent-forked.jsonl"), [
            spawn,
            ClaudeResult(3, "fork", "Fork started"),
            ClaudeUsage(4, "fork-first", 108, 4),
            ClaudeUsage(5, "fork-next", 130, 6)
        ]);
        File.WriteAllLines(path, [
            ClaudeRecord(1, "user", new { content = FirstPrompt }),
            spawn,
            ClaudeResult(6, "fork", "Fork finished", new { agentId = "forked" }),
            ClaudeUsage(7, "before-compaction", 130, 10),
            JsonSerializer.Serialize(new { timestamp = Time(8), type = "system", subtype = "compact_boundary", cwd = context.LeftPath }),
            ClaudeUsage(9, "after-compaction", 60, 10),
            ClaudeUsage(10, "later", 80, 5)
        ]);
        context.AgentSessions.ActivityReader = (_, token) => Reader().ReadActivityAsync(session, token);
        return session;
    }

    internal AgentSession MixedCalls()
    {
        var path = Path.Combine(context.FixturePath, "mixed-calls.jsonl");
        File.WriteAllLines(path, [
            Meta(0), Message(1, "user", FirstPrompt),
            Row(2, "response_item", new { type = "reasoning" }),
            Command(2, MixedCommand, "Project guide", 0),
            Usage(3, "priced", 100, cached_input_tokens: 40, reasoning_output_tokens: 3),
            Row(4, "response_item", new { type = "reasoning" }),
            Command(4, "Write-Output 'Ready'", "Ready", 0),
            Usage(5, "short", 150),
            Row(6, "response_item", new { type = "reasoning" }),
            Usage(6, "follow-up", 165),
            Item(7, new { type = "McpToolCall", id = "unpriced", server = "context7", tool = "query-docs", status = "completed" })
        ]);
        var session = context.AgentSessions.AddCodexSession("Review mixed actions", context.LeftPath, DateTimeOffset.UtcNow) with
        {
            TranscriptPath = path
        };
        context.AgentSessions.ActivityReader = (_, token) => Reader().ReadActivityAsync(session, token);
        return session;
    }

    internal AgentSession ToolResults()
    {
        var path = Path.Combine(context.FixturePath, "tool-results.jsonl");
        File.WriteAllLines(path, [
            Meta(0), Message(1, "user", FirstPrompt),
            ToolRequest(2, "exec", "images", custom: true),
            Item(3, new { type = "ImageView", id = "first-image", path = "first.png", status = "completed" }),
            Item(4, new { type = "ImageView", id = "second-image", path = "second.png", status = "completed" }),
            Usage(5, "view", 100),
            ToolResult(6, "images", new[] { new { type = "input_image" }, new { type = "input_image" } }, custom: true),
            ToolRequest(7, "sleep", "sleep"), Usage(7, "pause", 4517),
            Item(8, new { type = "Extension", id = "sleep", status = "completed" }),
            ToolResult(8, "sleep", "Slept"),
            ToolRequest(9, "exec_command", "start"), Usage(9, "start", 4532), ToolResult(10, "start", "Job started"),
            ToolRequest(11, "wait", "wait"), Usage(11, "wait", 4549), ToolResult(12, "wait", "First output from job"),
            ToolRequest(13, "write_stdin", "poll"), Usage(13, "poll", 4589), ToolResult(14, "poll", "More output from job"),
            Row(15, "response_item", new { type = "reasoning" }), Usage(15, "finish", 4619)
        ]);
        var session = context.AgentSessions.AddCodexSession("Read delivered tool results", context.LeftPath, DateTimeOffset.UtcNow) with
        {
            TranscriptPath = path
        };
        context.AgentSessions.ActivityReader = (_, token) => Reader().ReadActivityAsync(session, token);
        return session;
    }

    private static string ToolRequest(int at, string name, string call_id, bool custom = false) => Row(at, "response_item",
        new
        {
            type = custom ? "custom_tool_call" : "function_call",
            name,
            call_id,
            arguments = custom ? "" : "{}",
            input = ""
        });

    private static string ToolResult(int at, string call_id, object output, bool custom = false) => Row(at, "response_item",
        new
        {
            type = custom ? "custom_tool_call_output" : "function_call_output",
            call_id,
            output
        });

    internal AgentSession TraceChart()
    {
        var path = Path.Combine(context.FixturePath, "trace-chart.jsonl");
        File.WriteAllLines(path, [
            Meta(0), Message(1, "user", FirstPrompt), Row(2, "response_item", new { type = "reasoning" }),
            Command(2, "Get-Content 'docs/Guide.md'", "Project guide", 0, "read"),
            Command(2, "Set-Content 'notes.txt' 'reviewed'", "Updated notes", 0, "edit"),
            Command(2, "dotnet build", "Passed", 0, "run"),
            Command(2, "dotnet test", "One test failed", 1, "failed"),
            Usage(3, "tools", 200),
            Row(4, "response_item", new { type = "reasoning" }), Usage(4, "finish", 510),
            Message(5, "assistant", FailedToolReply),
            Item(6, new
            {
                type = "McpToolCall", id = "failed-mcp", server = "fixture", tool = "check", status = "failed",
                result = new { content = new[] { new { text = "Service failed" } } }
            }),
            Usage(6, "failed-reply", 520),
            Message(7, "assistant", ReplyWithoutTools), Usage(7, "plain-reply", 530, reasoning_output_tokens: 1, output_tokens: 2),
            Message(8, "assistant", ReplyWithoutUsage), Message(9, "user", PromptWithoutReply)
        ]);
        var session = context.AgentSessions.AddCodexSession("Show context on Trace", context.LeftPath, DateTimeOffset.UtcNow) with
        {
            TranscriptPath = path
        };
        context.AgentSessions.ActivityReader = (_, token) => Reader().ReadActivityAsync(session, token);
        return session;
    }

    internal AgentSession FileContext()
    {
        var path = Path.Combine(context.FixturePath, "file-context.jsonl");
        File.WriteAllLines(path, [
            Meta(0), Message(1, "user", FirstPrompt), Usage(2, "start", 100),
            Command(3, "Get-Content 'src/minor/C.cs'", "Small source file", 0), Usage(4, "minor", 2100),
            Command(5, "Get-Content 'src/major/B.cs'; Get-Content 'src/major/A.cs'; Get-Content 'src/major/A.cs'",
                "Contents of both files", 0), Usage(6, "major", 22100),
            Command(7, "Get-Content 'docs/Tiny.md'", "Small guide", 0), Usage(8, "tiny", 24100),
            Command(9, "Set-Content 'writer/Only.cs' 'updated'", "Updated", 0), Usage(10, "writer", 29100),
            Message(11, "user", SecondPrompt), Usage(12, "second", 29110),
            Command(13, "Get-Content 'docs/Tiny.md'", "Read the guide again", 0), Usage(14, "second-read", 39110),
            Command(15, $"Set-Content 'writer/{LongFileName}' 'updated'", "Updated", 0), Usage(16, "second-write", 79110)
        ]);
        var session = context.AgentSessions.AddCodexSession("Compare file context", context.LeftPath, DateTimeOffset.UtcNow) with
        {
            TranscriptPath = path
        };
        context.AgentSessions.ActivityReader = (_, token) => Reader().ReadActivityAsync(session, token);
        return session;
    }

    internal AgentSession PowerShellReadDiagnostics()
    {
        var path = Path.Combine(context.FixturePath, "powershell-diagnostics.jsonl");
        File.WriteAllLines(path, [
            Meta(0), Message(1, "user", FirstPrompt),
            Command(2, FileActionFixture.InvalidReadList, FileActionFixture.ParserError, 1),
            Command(3, FileActionFixture.InvalidReadOperand, FileActionFixture.BindingError, 1),
            Command(4, FileActionFixture.PartialRead, FileActionFixture.PartialReadOutput, 1), Usage(5, "reads", 100)
        ]);
        var session = context.AgentSessions.AddCodexSession("Review failed PowerShell reads", context.LeftPath, DateTimeOffset.UtcNow) with
        {
            TranscriptPath = path
        };
        context.AgentSessions.ActivityReader = (_, token) => Reader().ReadActivityAsync(session, token);
        return session;
    }

    internal Task<SessionActivityReport> Read(AgentSession session) => Reader().ReadActivityAsync(session, default);

    internal void WriteMetricUsage(AgentSession session, int inputTokens) => File.WriteAllLines(session.TranscriptPath!, [
        Meta(0), Message(1, "user", FirstPrompt), Usage(2, "metrics", inputTokens)
    ]);

    internal void AppendRead(AgentSession session, int at, string file, string? prompt = null)
    {
        var records = new List<string>();
        if (prompt != null)
            records.Add(Message(at, "user", prompt));
        records.Add(Command(at, $"Get-Content '{file}'", "Recorded file content", 0));
        if (prompt != null)
            records.Add(Usage(at, $"refresh-{at}", 300));
        File.AppendAllLines(session.TranscriptPath!, records);
    }

    internal async Task<string> LocalFilesAsync()
    {
        await GitFixture.InitializeAsync(context.LeftPath);
        hasRepository = true;
        File.WriteAllText(Path.Combine(context.LeftPath, ".gitignore"), "src/" + LongFileName + "\n");
        var source = Path.Combine(context.LeftPath, "src");
        Directory.CreateDirectory(source);
        var path = Path.Combine(source, "Main.cs");
        File.WriteAllText(path, "class Main {}");
        return path;
    }

    public void Dispose()
    {
        if (hasRepository)
            GitFixture.AllowCleanup(context.LeftPath);
    }

    private SessionTranscriptReader Reader() => new(context.FixturePath, context.FixturePath);

    private string Meta(int at) => Row(at, "session_meta", new { cwd = context.LeftPath, model = "gpt-5.4" });
    private static string Time(int at) => new DateTimeOffset(2026, 12, 8, 11, 45, 0, TimeSpan.Zero).AddSeconds(at).ToString("O");
    private static string Row(int at, string type, object payload) => JsonSerializer.Serialize(new { timestamp = Time(at), type, payload });
    private static string Message(int at, string role, string content) => Row(at, "response_item", new { type = "message", role, content });
    private static string Item(int at, object item) => Row(at, "event_msg", new { type = "item_completed", item });
    private static string Usage(int at, string response_id, int input_tokens, int cached_input_tokens = 0,
        int? reasoning_output_tokens = null, int output_tokens = 10) => Row(at, "token_usage_record", new
        {
            response_id,
            model = "gpt-5.4",
            usage = new
            {
                input_tokens,
                cached_input_tokens,
                output_tokens,
                reasoning_output_tokens
            }
        });

    private static string Command(int at, string command, string output, int exit, string? id = null) => Item(at, new
    {
        type = "CommandExecution",
        id = id ?? $"tool-{at}",
        status = "completed",
        command = new[] { "pwsh", "-Command", command },
        aggregated_output = output,
        exit_code = exit
    });

    private string ClaudeRecord(int at, string type, object message) =>
        JsonSerializer.Serialize(new
        {
            timestamp = Time(at),
            type,
            cwd = context.LeftPath,
            message
        });

    private string ClaudeUsage(int at, string id, int input, int output) => ClaudeRecord(at, "assistant", new
    {
        id,
        model = "claude-opus-4-5",
        usage = new
        {
            input_tokens = input,
            output_tokens = output
        },
        content = "Working on it."
    });

    private string ClaudeResult(int at, string tool_use_id, string content, object? toolUseResult = null) =>
        JsonSerializer.Serialize(new
        {
            timestamp = Time(at),
            type = "user",
            cwd = context.LeftPath,
            toolUseResult,
            message = new
            {
                content = new[] { new { type = "tool_result", tool_use_id, content } }
            }
        });
}

internal sealed class SessionActivityProbe(ProbeContext context)
{
    internal Window Window => context.Window.SessionInspector ?? throw new InvalidOperationException("No inspector is open.");
    internal T Control<T>(string id) where T : Control => Window.GetVisualDescendants().OfType<T>()
        .First(item => item.GetValue(FeedbackTarget.IdProperty) == "SessionActivity." + id);
    internal bool HasText(string fragment) => Window.GetVisualDescendants().OfType<TextBlock>()
        .Any(item => item.IsEffectivelyVisible && item.Text?.Contains(fragment, StringComparison.Ordinal) == true);
    internal Task Ready(string fragment) => WorkspaceProbe.WaitAsync(() => HasText(fragment));
    internal Task Click(Control item) => context.ClickAsync(item, target: Window);
    internal string MetricText(string id) => AutomationProperties.GetName(Control<TextBlock>(id))!;
    internal bool HasControl(string id) => Window.GetVisualDescendants().OfType<Control>()
        .Any(item => item.GetValue(FeedbackTarget.IdProperty) == "SessionActivity." + id);

    internal void CheckMetricColors()
    {
        var headerContext = Control<TextBlock>("totalTokensAndCost").Inlines!.OfType<Run>().ToArray();
        var headerCost = Control<TextBlock>("apiCost");
        var headerCostRuns = headerCost.Inlines!.OfType<Run>().ToArray();
        CheckMetricRuns(headerContext[0], headerContext[1], "Context", "#65B8FF");
        CheckMetricRuns(headerCostRuns[0], headerCostRuns[1], "API cost", "#FFD278");
        Check(headerCostRuns[0].FontWeight == FontWeight.Bold && headerCost.FontSize > 17, "Info emphasizes the cost amount");
    }

    internal async Task CheckCaptionTooltipAsync(TextBlock caption, string expected)
    {
        Window.MouseMove(caption.TranslatePoint(new Point(8, caption.Bounds.Height / 2), Window)!.Value);
        await FileOperationProbe.WaitUntilAsync(() => ToolTip.GetIsOpen(caption));
        await context.SettleAsync();
        var tip = (TextBlock)ToolTip.GetTip(caption)!;
        Equal(expected, tip.Text, "The hover tooltip preserves the full prompt and its line breaks");
        Check(tip.TextLayout.TextLines.Count > 1,
            $"The tooltip lays out more than one line ({tip.Bounds.Size}, {tip.DesiredSize}, MaxLines {tip.MaxLines})");
        Window.MouseMove(new Point(8, 8));
        await FileOperationProbe.WaitUntilAsync(() => !ToolTip.GetIsOpen(caption));
    }

    internal void CheckTraceLegend()
    {
        var legend = Control<Grid>("legend");
        var labels = legend.Children.OfType<TextBlock>().ToArray();
        Equal("Read,Other,Write", string.Join(',', labels.Select(label => label.Text)), "The legend names the three chart categories");
        Check(labels.All(label => Grid.GetRow(label) == 0 && label.Bounds.Width >= label.TextLayout.Width),
            "The chart labels fit in one row");
        var other = Control<TextBlock>("otherLegend");
        Check(Math.Abs(other.Bounds.Center.X - legend.Bounds.Width / 2) < 1, "Other aligns with the circle");
    }

    private static void CheckMetricRuns(Run value, Run label, string name, string color)
    {
        var amount = value.Text ?? "";
        Check(amount.Any(char.IsDigit) && !amount.Contains(name), "The colored part contains the amount");
        Equal(Color.Parse(color), ((ISolidColorBrush)value.Foreground!).Color, "The amount uses its metric color");
        Equal(name, label.Text!.Trim(), "The metric name has its own label");
        Equal(Color.Parse("#F1F5FA"), ((ISolidColorBrush)label.Foreground!).Color, "The label is white");
    }

    internal void CheckInlineSelection(string totalId, string selectionId)
    {
        var total = Control<TextBlock>(totalId);
        var selection = Control<TextBlock>(selectionId);
        var frame = (Border)selection.GetVisualParent()!;
        Equal(Color.Parse("#C7B6FF"), ((ISolidColorBrush)selection.Foreground!).Color, "Info shows the selected value in purple");
        Check(selection.IsEffectivelyVisible && !selection.Text!.Contains('(') &&
              ReferenceEquals(total.GetVisualParent(), frame.GetVisualParent()) && frame.Bounds.X > total.Bounds.Right &&
              frame.BorderThickness.Left == 1 && selection.Bounds.Width >= selection.TextLayout.Width &&
              selection.TextLayout.TextLines.All(line => !line.HasCollapsed),
            "The selected value fits after a thin divider to the right of its total");
        Equal(total.FontSize, selection.FontSize, "The selected value and the total use the same text size");
        Check(Math.Abs(total.Bounds.Y - frame.Bounds.Y - selection.Bounds.Y) < 1, "The selected value and the total line up");
    }

    internal void CheckActionNumbers()
    {
        foreach (var row in Control<StackPanel>("tokenSplit").Children.OfType<Grid>())
        {
            var total = row.Children.OfType<TextBlock>().Single(item => item.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.tokenKindTotal");
            var bar = row.Children.OfType<Grid>().Single();
            Check(total.Bounds.Right <= bar.Bounds.Left && total.Bounds.Width >= total.TextLayout.Width && bar.Bounds.Width > 0,
                "The action total fits before a visible bar");
            if (row.Children.OfType<Border>().SingleOrDefault() is { Child: TextBlock selected } frame)
                Check(frame.BorderThickness.Left == 1 && !selected.Text!.Contains('('), "The selected action amount follows a divider");
        }
    }

    internal async Task CheckContextTooltipsAsync(params (string Label, string Expected)[] rows)
    {
        Window.MouseMove(new Point(8, 8));
        await context.SettleAsync();
        foreach (var (label, expected) in rows)
        {
            var name = Control<StackPanel>("tokenSplit").GetVisualDescendants().OfType<TextBlock>().Single(item => item.Text == label);
            var row = (Grid)name.GetVisualParent()!;
            var bar = row.Children.OfType<Grid>().Single().Children.OfType<Grid>().Single();
            Check(ToolTip.GetTip(row) is TextBlock { Text: var text } && text!.Contains(expected, StringComparison.Ordinal),
                $"{label} explains how it counts context");
            foreach (var target in new Control[] { name, bar })
            {
                var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), Window)!.Value;
                var hit = Window.InputHitTest(point) as Visual;
                Check(hit?.FindAncestorOfType<Grid>(includeSelf: true) == row || hit?.GetVisualAncestors().Contains(row) == true,
                    $"The {label} {target.GetType().Name} can receive hover at {point} (hit {hit?.GetType().Name})");
                Window.MouseMove(point);
                await FileOperationProbe.WaitUntilAsync(() => ToolTip.GetIsOpen(row));
                Window.MouseMove(new Point(8, 8));
                await FileOperationProbe.WaitUntilAsync(() => !ToolTip.GetIsOpen(row));
                await context.SettleAsync();
            }
        }
    }

    internal async Task CaptureMaximizedAsync(string name, double scaling = 1)
    {
        var window = Window;
        var state = window.WindowState;
        var width = window.Width;
        var height = window.Height;
        window.SetScaleForTest(scaling);
        window.WindowState = WindowState.Maximized;
        window.Width = 1920 / scaling;
        window.Height = 1080 / scaling;
        await context.ScreenshotAsync(name, window);
        Equal(1920, (int)context.Measurements["frameWidth"], "The capture fills the simulated screen width");
        Equal(1080, (int)context.Measurements["frameHeight"], "The capture fills the simulated screen height");
        Check(Control<Grid>("layout").Bounds.Width >= window.Bounds.Width - 42, "Trace and Details use the full work area inside the window margins");
        window.WindowState = WindowState.Normal;
        window.SetScaleForTest(1);
        window.Width = width;
        window.Height = height;
        window.WindowState = state;
        await context.SettleAsync();
    }
    internal Task SelectTurn(string text) => Click(Caption(text));

    internal TextBlock Caption(string text) => Window.GetVisualDescendants().OfType<TextBlock>().Single(item =>
        item.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.turnCaption" && item.Text?.Contains(text) == true);

    internal string? TraceRole(string text) => AutomationProperties.GetName(TraceIcon(text));

    private PathIcon TraceIcon(string text) => Caption(text).GetVisualParent()!.GetVisualChildren().OfType<PathIcon>()
        .Single(item => item.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.turnRole");

    internal string? TraceCost(string text) => Caption(text).GetVisualParent()!
        .GetVisualChildren().OfType<TextBlock>().Single(item => item.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.turnCost").Text;

    private IEnumerable<Control> TraceCharts(string caption) => Caption(caption).GetVisualParent()!.GetVisualChildren().OfType<Control>()
        .Where(control => control.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.turnGlyph");

    internal async Task CheckTraceChart(string caption, string failedReply, string plainReply, string unmeasuredReply)
    {
        var chart = TraceCharts(caption).Single();
        Check(AutomationProperties.GetName(chart)?.StartsWith("520 added context tokens", StringComparison.Ordinal) == true,
            "The chart reports the row's total, including startup context");

        CheckTraceLegend();
        var userIcon = TraceIcon(caption);
        var userFailure = Caption(caption).GetVisualParent()!.GetVisualChildren().OfType<PathIcon>()
            .Single(item => item.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.turnFailure");
        Equal(TraceIcon(SessionActivityFixture.PromptWithoutReply).Data, userIcon.Data, "A failure keeps the user glyph on a prompt");
        Check(userIcon.Bounds.Right <= userFailure.Bounds.Left, "The user and failure glyphs do not overlap");
        var failures = new[] { userFailure, TraceIcon(failedReply) };
        var plainIcon = TraceIcon(plainReply);
        Check(failures.All(icon => Equals(icon.Data, plainIcon.Data) && icon.Foreground is ISolidColorBrush brush &&
            brush.Color == Color.Parse("#FF7B72") && AutomationProperties.GetName(icon)!.Contains("1 failed tool call")),
            "A failed tool call shows a red robot with a failure description on its Trace row");
        Equal(Color.Parse("#F1F5FA"), ((ISolidColorBrush)plainIcon.Foreground!).Color, "A reply without a failure keeps its white robot");
        var plainChart = TraceCharts(plainReply).Single();
        Equal("2 added context tokens · Read 0 · Other 2 · Write 0", AutomationProperties.GetName(plainChart),
            "A reply without tool calls puts all its added context in Other");
        var unmeasuredChart = TraceCharts(unmeasuredReply).Single();
        Equal("Reply text recorded · Added context unavailable", AutomationProperties.GetName(unmeasuredChart),
            "The tooltip explains the missing token count for a recorded reply");
        Check(!TraceCharts(SessionActivityFixture.PromptWithoutReply).Any(), "A prompt without recorded activity leaves the chart column empty");

        const string screenshot = "session-activity-trace-context";
        await context.ScreenshotAsync(screenshot, Window);
        var area = chart.TranslatePoint(default, Window)!.Value;
        using var bitmap = SkiaSharp.SKBitmap.Decode(Path.Combine(context.OutputPath, screenshot + ".png"));
        var pixels = ChartCenterLine(chart, bitmap);
        var colors = new[] { "6FA6E4", "F1F5FA", "E8A660" }.Select(SkiaSharp.SKColor.Parse).ToArray();
        var positions = colors.Select(color => Array.IndexOf(pixels, color)).ToArray();
        Check(positions.All(position => position >= 0) && positions.SequenceEqual(positions.Order()),
            "The chart shows the read bar, white circle and write bar in order");
        Check(pixels.Skip((int)chart.Bounds.Width / 2 - 10).Take(20).All(pixel => pixel == colors[1]),
            "The larger circle is solid white across the middle");
        foreach (var replyChart in new[] { plainChart, unmeasuredChart })
        {
            var replyPixels = ChartCenterLine(replyChart, bitmap);
            Check(replyPixels.Count(pixel => pixel == colors[1]) >= 2 && !replyPixels.Contains(colors[0]) && !replyPixels.Contains(colors[2]),
                "Both the very small measured reply and the reply without usage show a visible white dot");
        }
        var barHeight = Enumerable.Range(0, (int)chart.Bounds.Height).Count(y =>
            bitmap.GetPixel((int)area.X + positions[0] + 1, (int)area.Y + y) == colors[0]);
        Check(barHeight >= 9, "The read bar uses the taller layout");
    }

    internal async Task DragTurns(string start, string end)
    {
        var window = Window;
        window.UpdateLayout();
        var from = Caption(start).TranslatePoint(new Point(12, 8), window)!.Value;
        var to = Caption(end).TranslatePoint(new Point(12, 8), window)!.Value;
        window.MouseMove(from);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left);
        await context.SettleAsync();
    }

    internal TextBlock FileName(string name) => Window.GetVisualDescendants().OfType<TextBlock>().Single(item =>
        item.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.fileName" && item.Text?.EndsWith(name, StringComparison.Ordinal) == true);

    internal void CheckFileError(string path, bool wrapped = false)
    {
        var file = FileName(path);
        var toast = Control<Border>("fileErrorToast");
        Check(toast.Child is TextBlock { Text: "Unavailable", IsEffectivelyVisible: true } &&
              toast.BorderThickness.Top > 0 && toast.Background is ISolidColorBrush fill && fill.Color == Color.Parse("#4B242C"),
            "The file error has a visible message with a red background and border");
        Equal(path, file.Text, "The unavailable file shows the full recorded path");
        Check(file.TextTrimming == TextTrimming.None && file.MaxLines == 0, "The path can wrap without an ellipsis");
        Check(ReferenceEquals(file.GetVisualParent(), toast.GetVisualParent()), "The error belongs to the unavailable file's row");
        Check(wrapped ? toast.Bounds.Top >= file.Bounds.Bottom && toast.Bounds.Left == file.Bounds.Left :
                toast.Bounds.Left - file.Bounds.Right is >= 0 and <= 10 && toast.Bounds.Top < file.Bounds.Bottom,
            "The error appears next to the file text or wraps below it in a narrow row");
    }

    internal async Task PutFileAtViewportBottom(string path)
    {
        var rows = Control<ListBox>("fileRows");
        var file = FileName(path);
        var viewport = file.FindAncestorOfType<ScrollContentPresenter>()!;
        var bottom = file.TranslatePoint(new Point(0, file.Bounds.Height), viewport)!.Value.Y;
        var listChrome = rows.Bounds.Height - viewport.Bounds.Height;
        rows.MaxHeight = bottom + listChrome + 2;
        await context.SettleAsync();
        file = FileName(path);
        viewport = file.FindAncestorOfType<ScrollContentPresenter>()!;
        bottom = file.TranslatePoint(new Point(0, file.Bounds.Height), viewport)!.Value.Y;
        var gap = viewport.Bounds.Height - bottom;
        Check(gap is >= 0 and <= 4, $"The path ends near the bottom of the visible list (gap: {gap:0.##})");
    }

    internal void CheckFileErrorInViewport()
    {
        var toast = Control<Border>("fileErrorToast");
        var viewport = toast.FindAncestorOfType<ScrollContentPresenter>()!;
        var bottom = toast.TranslatePoint(new Point(0, toast.Bounds.Height), viewport)!.Value.Y;
        Check(bottom <= viewport.Bounds.Height + 1, "The list scrolls to show the error below the path");
    }

    internal void CheckFileNamesInOrder(params string[] names)
    {
        var positions = names.Select(name => FileName(name).TranslatePoint(default, Window)!.Value.Y).ToArray();
        Check(positions.Zip(positions.Skip(1)).All(pair => pair.First < pair.Second),
            "The named rows appear in order from top to bottom");
    }

    internal async Task CheckRepositorySummaryAsync(string expected)
    {
        var files = Control<ListBox>("fileRows");
        files.ScrollIntoView(files.Items[0]!);
        await WorkspaceProbe.WaitAsync(() => files.ContainerFromIndex(0)?.GetVisualDescendants().OfType<TextBlock>()
            .Any(text => text.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.fileRoot") == true);
        var heading = files.ContainerFromIndex(0)!.GetVisualDescendants().OfType<TextBlock>()
            .Single(text => text.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.fileRoot");
        Equal(expected, heading.Text, "The repository heading counts each visible file once per action");
    }

    internal Color FileColor(string name) => ((ISolidColorBrush)FileName(name).Foreground!).Color;

    internal async Task<Image> CheckFileAppearance(string name, bool folder = false)
    {
        var text = FileName(name);
        Equal("Segoe UI", text.FontFamily.Name, "File names use the main panels' font");
        Equal(14d, text.FontSize, "File names use the main panels' font size");
        var id = folder ? "SessionActivity.folderIcon" : "SessionActivity.fileIcon";
        var icon = text.FindAncestorOfType<Grid>()!.GetVisualChildren().OfType<Image>()
            .Single(image => image.GetValue(FeedbackTarget.IdProperty) == id);
        var size = (int)Math.Ceiling(16 * Window.RenderScaling);
        await WorkspaceProbe.WaitAsync(() => icon.Source is Avalonia.Media.Imaging.Bitmap bitmap && bitmap.PixelSize.Width == size);
        Equal(16d, icon.Bounds.Width, "The Windows icon occupies the same slot as in the main panel");
        return icon;
    }

    internal ToggleButton Filter(string name) => Control<WrapPanel>("fileFilters").Children.OfType<ToggleButton>()
        .Single(button => Equals(button.Content, name));

    internal Color FilterColor(string name) => ((ISolidColorBrush)FilterPart<TextBlock>(name, "Label").Foreground!).Color;
    internal Color FilterBackground(string name) => ((ISolidColorBrush)FilterPart<Border>(name, "Face").Background!).Color;
    internal bool FilterHasCheck(string name) => FilterPart<Control>(name, "Check").Opacity > 0;

    private T FilterPart<T>(string name, string part) where T : Control => Filter(name).GetVisualDescendants().OfType<T>()
        .Single(control => control.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.fileFilter" + part);

    internal string? FileBatchNumber(string name) => FileRow(FileName(name)).GetVisualChildren().OfType<TextBlock>()
        .Single(item => item.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.fileBatchNumber").Text;

    internal async Task<ContextMenu> OpenFileMenu(string name)
    {
        var file = FileName(name);
        var row = FileRow(file);
        var point = file.TranslatePoint(new Point(14, file.Bounds.Height / 2), Window)!.Value;
        Window.MouseMove(point);
        Window.MouseDown(point, MouseButton.Right);
        Window.MouseUp(point, MouseButton.Right);
        await WorkspaceProbe.WaitAsync(() => row.ContextMenu?.IsOpen == true);
        return row.ContextMenu!;
    }

    private static Grid FileRow(TextBlock file) => file.GetVisualAncestors().OfType<Grid>()
        .First(grid => grid.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.fileRow");
    internal Task Mode(string title)
    {
        var tabs = Control<TabControl>("detailTabs");
        return Click(tabs.Items.OfType<TabItem>().Single(item => Equals(item.Header, title)));
    }

    internal Button Call(string tool, string? argument = null) => Window.GetVisualDescendants().OfType<Button>().Single(button =>
        button.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.call" &&
        AutomationProperties.GetName(button) is { } name && name.Split(' ', 3)[1] == tool &&
        (argument == null || name.Contains(argument, StringComparison.Ordinal)));

    internal T CallField<T>(Button call, string id) where T : Control => call.FindAncestorOfType<Grid>()!
        .GetVisualDescendants().OfType<T>()
        .Single(item => item.GetValue(FeedbackTarget.IdProperty) == "SessionActivity." + id);

    internal string CallContext(Button call)
    {
        var tooltip = ((TextBlock)ToolTip.GetTip(CallField<Control>(call, "callContext"))!).Text!;
        return tooltip == "Added context unavailable" ? "—" : tooltip.Split(' ', 2)[0];
    }

    internal async Task CheckCallChartsAsync(Button mixed, Button shortCall)
    {
        var chart = CallField<Control>(mixed, "callContext");
        var small = CallField<Control>(shortCall, "callContext");
        Equal(Control<TextBlock>("callContextHeading").Bounds.Width, chart.Bounds.Width,
            "The left heading and chart share the same column width");
        const string screenshot = "session-activity-call-charts";
        await context.ScreenshotAsync(screenshot, Window);
        using var bitmap = SkiaSharp.SKBitmap.Decode(Path.Combine(context.OutputPath, screenshot + ".png"));
        var pixels = ChartCenterLine(chart, bitmap);
        var colors = new[] { "6FA6E4", "F1F5FA", "E8A660" }.Select(SkiaSharp.SKColor.Parse).ToArray();
        var positions = colors.Select(color => Array.IndexOf(pixels, color)).ToArray();
        Check(positions[0] >= 0 && positions[1] < 0 && positions[2] > positions[0],
            "Tool Calls shows a blue read bar before an orange write bar");
        var shortPixels = ChartCenterLine(small, bitmap);
        Check(shortPixels.Contains(colors[1]) && !shortPixels.Contains(colors[0]) && !shortPixels.Contains(colors[2]),
            "A shell call without reads or writes shows a white circle");
        var outside = new Point(8, 8);
        Window.MouseMove(outside);
        await context.SettleAsync();
        var point = chart.TranslatePoint(new Point(chart.Bounds.Width / 2, chart.Bounds.Height / 2), Window)!.Value;
        var hit = Window.InputHitTest(point);
        Check(ReferenceEquals(hit, chart), $"The chart receives hover at {point} (hit {hit?.GetType().Name})");
        // Check the hover and popup without depending on the headless dispatcher's tooltip timer.
        ToolTip.SetShowDelay(chart, 0);
        Window.MouseMove(point);
        Check(chart.IsPointerOver, "The pointer entered the Added context chart");
        await FileOperationProbe.WaitUntilAsync(() => ToolTip.GetIsOpen(chart));
        Window.MouseMove(outside);
        await FileOperationProbe.WaitUntilAsync(() => !ToolTip.GetIsOpen(chart));
    }

    private SkiaSharp.SKColor[] ChartCenterLine(Control glyph, SkiaSharp.SKBitmap bitmap)
    {
        var origin = glyph.TranslatePoint(default, Window)!.Value;
        return Enumerable.Range(0, (int)glyph.Bounds.Width)
            .Select(x => bitmap.GetPixel((int)origin.X + x, (int)(origin.Y + glyph.Bounds.Height / 2))).ToArray();
    }

    internal void CheckImageResultContext(string amount)
    {
        var images = Window.GetVisualDescendants().OfType<Button>().Where(button =>
            button.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.call" &&
            AutomationProperties.GetName(button)?.Contains("View image", StringComparison.OrdinalIgnoreCase) == true).ToArray();
        Equal(2, images.Length, "Both View image rows are visible");
        foreach (var image in images)
            Equal(amount, CallContext(image), "Each image row shows its approximate share");
    }

    internal Color CallTextColor(Button call) => ((ISolidColorBrush)CallField<TextBlock>(call, "callText").Foreground!).Color;

    internal void CheckSingleCallLine(Button call)
    {
        var title = CallField<TextBlock>(call, "callText");
        var chart = CallField<Control>(call, "callContext");
        var row = call.FindAncestorOfType<Grid>()!;
        Check(title.TextLayout.TextLines.Count == 1 &&
              Math.Abs(title.TranslatePoint(new Point(0, title.Bounds.Height / 2), row)!.Value.Y - chart.Bounds.Center.Y) <= 1 &&
              row.GetVisualDescendants().OfType<TextBlock>().Count() == 1 && Grid.GetColumn(chart) == 0,
            "The context chart is on the left, with the call caption as the only visible text");
    }

    internal string? FileContext(string name) => AutomationProperties.GetName(FileChart(name));

    private Control FileChart(string name) => FileRow(FileName(name)).Children.OfType<Control>()
        .Single(control => control.GetValue(FeedbackTarget.IdProperty) == "SessionActivity.fileGlyph");

    internal async Task CheckFileBarsAsync(string readName, string smallReadName, string writeName, string screenshot)
    {
        var read = FileChart(readName);
        var write = FileChart(writeName);
        Equal(94d, read.Bounds.Width, "The file chart uses the narrower width without the circle");
        Equal(read.Bounds.Width, write.Bounds.Width, "Read and write rows share the same chart width");
        Check(!FileContext(readName)!.Contains("Other"), "The file chart describes only reads and writes");
        await context.ScreenshotAsync(screenshot, Window);
        using var bitmap = SkiaSharp.SKBitmap.Decode(Path.Combine(context.OutputPath, screenshot + ".png"));
        var readPixels = ChartCenterLine(read, bitmap);
        var writePixels = ChartCenterLine(write, bitmap);
        var center = readPixels.Length / 2;
        var blue = SkiaSharp.SKColor.Parse("6FA6E4");
        var orange = SkiaSharp.SKColor.Parse("E8A660");
        Equal(blue, readPixels[center - 2], "The read bar starts at the left of the center line");
        Equal(orange, writePixels[center + 2], "The write bar starts at the right of the center line");
        var smallReadPixels = ChartCenterLine(FileChart(smallReadName), bitmap);
        var smallWidth = smallReadPixels.Count(pixel => pixel == blue);
        var readWidth = readPixels.Count(pixel => pixel == blue);
        var writeWidth = writePixels.Count(pixel => pixel == orange);
        Check(smallWidth is >= 8 and <= 9 && readWidth is >= 44 and <= 45 && writeWidth is >= 21 and <= 23,
            $"The fixed width scale shows 2K, 10K, and 5K in proportion (measured {smallWidth}, {readWidth}, and {writeWidth})");
        Equal(10, FileBarHeight(read, bitmap, center - 10, blue), "A 10K bar stays at the base height");
        var origin = read.TranslatePoint(default, Window)!.Value;
        var x = (int)origin.X + center;
        var y = (int)origin.Y + 3;
        var axisBlue = Math.Max(bitmap.GetPixel(x - 1, y).Blue, bitmap.GetPixel(x, y).Blue);
        Check(axisBlue > bitmap.GetPixel(x + 3, y).Blue + 15, "The center line is visible against the selection background");
    }

    internal async Task CheckTallFileBarAsync(string name, bool read, double remainingHeightShare, string screenshot)
    {
        var chart = FileChart(name);
        Check(ToolTip.GetTip(chart) is TextBlock { Text: var help } && help!.Contains("Larger amounts increase bar height"),
            "The tooltip explains how bars above 10K are drawn");
        await context.ScreenshotAsync(screenshot, Window);
        using var bitmap = SkiaSharp.SKBitmap.Decode(Path.Combine(context.OutputPath, screenshot + ".png"));
        var pixels = ChartCenterLine(chart, bitmap);
        var edge = read ? 2 : pixels.Length - 3;
        var sample = read ? edge + 10 : edge - 10;
        var bar = pixels[sample];
        Equal(bar, pixels[edge], "The tall bar reaches the full width");
        Equal(FileRow(FileName(name)).Bounds.Height, chart.Bounds.Height, "The chart fills the row height");
        var height = FileBarHeight(chart, bitmap, sample, bar);
        var expected = chart.Bounds.Height - (chart.Bounds.Height - 10) * remainingHeightShare;
        // The pixel count can omit the two antialiased edges.
        Check(height > 10 && height < chart.Bounds.Height && Math.Abs(height - expected) <= 2,
            $"The tall bar approaches the row height (expected {expected:0.#}, measured {height})");
    }

    private int FileBarHeight(Control chart, SkiaSharp.SKBitmap bitmap, int offset, SkiaSharp.SKColor color)
    {
        var origin = chart.TranslatePoint(default, Window)!.Value;
        return Enumerable.Range(0, (int)chart.Bounds.Height)
            .Count(y => bitmap.GetPixel((int)origin.X + offset, (int)origin.Y + y) == color);
    }

    internal Task EnsureFolderOpen(string title)
    {
        var button = FileName(title).FindAncestorOfType<Button>()!;
        return AutomationProperties.GetName(button) == "Expand " + title ? ToggleFolder(title, open: false) : Task.CompletedTask;
    }

    internal async Task<Window> OpenCall(Button call)
    {
        await Click(call);
        await WorkspaceProbe.WaitAsync(() => Window.OwnedWindows.Any(dialog => dialog.IsVisible && dialog.Title == "Tool call"));
        return Window.OwnedWindows.Single(dialog => dialog.IsVisible && dialog.Title == "Tool call");
    }

    internal Task ToggleFolder(string title, bool open, bool onName = false)
    {
        var folder = FileName(title);
        var button = folder.FindAncestorOfType<Button>()!;
        Equal((open ? "Collapse " : "Expand ") + title, AutomationProperties.GetName(button), "The disclosure reports the current state");
        return onName ? context.ClickPartAsync(folder, 0.02, 0.5, Window) : Click(FolderTriangle(folder));
    }

    internal void CheckFolderAlignment(string title, string child)
    {
        var folder = FileName(title);
        var triangle = FolderTriangle(folder);
        var icon = folder.FindAncestorOfType<Grid>()!.GetVisualChildren().OfType<Image>().Single();
        var gap = Left(icon) - Left(triangle) - triangle.Bounds.Width;
        Check(gap >= 0 && gap <= 8, "The disclosure triangle sits next to the folder icon");
        Equal(8d, Left(folder) - Left(icon) - icon.Bounds.Width, "The folder icon uses the main panel's spacing before the name");
        Check(Left(FileName(child)) - Left(folder) >= 16, "The child file is visibly indented from the folder name");
    }

    internal async Task CaptureNarrowFileTreeAsync(string folder, string child)
    {
        var window = Window;
        var state = window.WindowState;
        var width = window.Width;
        var height = window.Height;
        window.WindowState = WindowState.Normal;
        window.Width = 560;
        window.Height = 1040;
        window.SetScaleForTest(1.5);
        await context.SettleAsync();
        await CheckFileAppearance(folder, folder: true);
        await CheckFileAppearance(child);
        await context.ScreenshotAsync("session-activity-file-tree-narrow-150", window);
        CheckFolderAlignment(folder, child);
        await ToggleFolder(folder, open: true);
        Check(!HasText(child), "The triangle collapses the folder at 150% scale");
        await ToggleFolder(folder, open: false);
        await Ready(child);
        window.Width = width;
        window.Height = height;
        window.SetScaleForTest(1);
        window.WindowState = state;
        await context.SettleAsync();
    }

    private double Left(Control control) => control.TranslatePoint(default, Window)!.Value.X;

    private static PathIcon FolderTriangle(TextBlock folder) => folder.GetVisualParent()!.GetVisualChildren().OfType<PathIcon>().Single();

    internal void CheckWrappedName(string file)
    {
        var name = Window.GetVisualDescendants().OfType<TextBlock>()
            .Single(item => item.IsEffectivelyVisible && item.Text?.Contains(file, StringComparison.Ordinal) == true);
        Check(name.TextWrapping == Avalonia.Media.TextWrapping.Wrap && name.Bounds.Height > name.FontSize * 2,
            "The complete name is displayed on more than one line");
    }
}
