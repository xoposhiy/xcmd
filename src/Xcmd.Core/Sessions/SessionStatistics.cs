// @implements view-recent-agent-sessions
namespace Xcmd.Core.Sessions;

public sealed record SessionStatistics(int ToolCalls, int Prompts, TimeSpan? PromptSpan, long? ContextTokens,
    long? ContextWindow, decimal? CostUsd, string? Model, long? TotalTokens = null);
