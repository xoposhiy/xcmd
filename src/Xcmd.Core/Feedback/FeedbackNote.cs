// @implements keep-feedback
namespace Xcmd.Core.Feedback;

public sealed record FeedbackInteraction(string Action, string ElementId, string ElementName);
public sealed record FeedbackNote(string Id, string Release, string ElementId, string ElementName,
    string PanelPath, string Text, DateTimeOffset CreatedAt, string? ResolvedIn = null, string? Resolution = null, FeedbackInteraction[]? Interactions = null);
