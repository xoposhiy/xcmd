// @implements view-recent-agent-sessions
using System.Text.Json;
using Xcmd.Infrastructure.SessionInspection.Json;

namespace Xcmd.Infrastructure.SessionMetrics;

internal sealed class CodexStatistics(Guid session) : TranscriptStatistics
{
    private readonly PromptTimes legacyPrompts = new();
    private readonly PromptTimes messagePrompts = new();
    protected override PromptTimes UserPrompts => Prompts.Count > 0 ? Prompts : legacyPrompts.Count > 0 ? legacyPrompts : messagePrompts;

    public override void Record(JsonElement record)
    {
        var data = record.Field("payload");
        if (!IsSessionRecord(data))
            return;
        var type = data.Str("type");
        switch (record.Str("type"))
        {
            case "session_meta":
                RecordSessionMetadata(data);
                break;
            case "turn_context":
                RecordTurnContext(data);
                break;
            case "response_item":
                RecordResponseItem(data, type, record);
                break;
            case "event_msg":
                RecordEventMessage(data, type, record);
                break;
            case "token_usage_record":
                ContextTokens = Tokens(data.Field("usage"), "total_tokens") ?? ContextTokens;
                break;
        }
    }

    private bool IsSessionRecord(JsonElement data) =>
        !Guid.TryParse(data.Str("thread_id"), out var owner) || owner == session;

    private void RecordSessionMetadata(JsonElement data) =>
        ContextWindow = Tokens(data, "context_window") ?? ContextWindow;

    private void RecordTurnContext(JsonElement data)
    {
        if (data.Str("model") is { Length: > 0 } model)
            Model = model;
    }

    private void RecordResponseItem(JsonElement data, string type, JsonElement record)
    {
        if (type is "function_call" or "custom_tool_call" or "web_search_call" or "local_shell_call" or "image_generation_call" or "tool_search_call")
            ToolCall(data.Str("call_id") is { Length: > 0 } call ? call : data.Str("id"));
        else if (type == "message" && data.Str("role") == "user")
            messagePrompts.Add(record);
    }

    private void RecordEventMessage(JsonElement data, string type, JsonElement record)
    {
        switch (type)
        {
            case "item_completed" when data.Field("item").Str("type") == "UserMessage":
                Prompts.Add(record);
                break;
            case "user_message":
                legacyPrompts.Add(record);
                break;
            case "task_started":
                ContextWindow = Tokens(data, "model_context_window") ?? ContextWindow;
                break;
            case "token_count":
                RecordTokenCount(data.Field("info"));
                break;
        }
    }

    private void RecordTokenCount(JsonElement info)
    {
        ContextTokens = Tokens(info.Field("last_token_usage"), "total_tokens") ?? ContextTokens;
        TotalTokens = Tokens(info.Field("total_token_usage"), "total_tokens") ?? TotalTokens;
        ContextWindow = Tokens(info, "model_context_window") ?? ContextWindow;
    }
}
