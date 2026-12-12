// @tests collect-file-action-dataset, benchmark-file-action-recognition
using Sminer.Transcripts;
using Sminer.Labeling;
using static Sminer.Tests.Infrastructure.Calls;

namespace Sminer.Tests;

public class TranscriptCallsTests
{
    [Fact]
    public void Claude_call_has_tool_input_and_the_tool_result_the_agent_saw()
    {
        string[] transcript =
        [
            ClaudeToolUse("toolu_1", "cat README.md"),
            ClaudeToolResult("toolu_1", "# Project readme"),
            ClaudeToolUse("toolu_2", "ls"),
        ];

        var call = TranscriptCalls.Find(transcript, "toolu_1");

        Assert.NotNull(call);
        Assert.Contains("cat README.md", call.Input);
        Assert.Contains("# Project readme", call.Output);
        Assert.DoesNotContain("NOT VISIBLE", call.Output);
        Assert.DoesNotContain("ls", call.Input.Split('\n'));
    }

    [Theory]
    [InlineData("Read", false, "AQID", true)]
    [InlineData("Read", true, "AQID", false)]
    [InlineData("Read", false, "<removed>", false)]
    [InlineData("Read", false, "", false)]
    [InlineData("Other", false, "AQID", false)]
    public void Only_a_successful_read_with_image_data_gets_an_image_read_label(
        string tool, bool failed, string data, bool fullRead)
    {
        string[] transcript =
        [
            $$$"""
            {"cwd":"C:/repo","message":{"content":[{"type":"tool_use","id":"toolu_1","name":"{{{tool}}}","input":{"file_path":"image.png"}}]}}
            """,
            $$$"""
            {"message":{"content":[{"type":"tool_result","tool_use_id":"toolu_1","is_error":{{{(failed ? "true" : "false")}}},"content":[{"type":"image","source":{"type":"base64","media_type":"image/jpeg","data":"{{{data}}}"}}]}]}}
            """,
        ];
        var call = TranscriptCalls.Find(transcript, "toolu_1");
        Assert.NotNull(call);
        var labels = CallLabeler.Label(call, [new(@"C:\repo\image.png", AccessKind.Read, true, null)]);
        var label = Assert.Single(labels);
        Assert.Equal(fullRead ? FileAction.ReadFull : null, label.Action);
        Assert.Equal(fullRead ? LabelBasis.ToolResult : LabelBasis.Mention, label.Basis);
        Assert.Null(label.Size);
    }

    [Fact]
    public void Call_without_result_is_not_ready()
    {
        Assert.Null(TranscriptCalls.Find([ClaudeToolUse("toolu_1", "cat README.md")], "toolu_1"));
    }

    [Fact]
    public void Codex_function_output_is_decoded_from_embedded_json()
    {
        string[] transcript =
        [
            CodexFunctionCall("call_1", "Get-Content README.md"),
            CodexFunctionOutput("call_1", "# Project readme\r\nThis project collects labeled tool calls."),
        ];

        var call = TranscriptCalls.Find(transcript, "call_1");

        Assert.NotNull(call);
        Assert.Contains("Get-Content README.md", call.Input);
        Assert.Contains("This project collects labeled tool calls.", call.Output);
    }

    [Fact]
    public void Codex_command_item_has_command_input_and_aggregated_output()
    {
        var call = TranscriptCalls.Find([CodexCommandCompleted("exec-1", "Get-Content a.md", "first line of a.md")], "exec-1");

        Assert.NotNull(call);
        Assert.Contains("Get-Content a.md", call.Input);
        Assert.Contains("first line of a.md", call.Output);
    }
}
