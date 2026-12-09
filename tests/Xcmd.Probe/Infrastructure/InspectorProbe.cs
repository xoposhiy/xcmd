// @tests agent-session-overview, agent-session-file-actions, open-viewers
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using Xcmd.Desktop.Shared.Ui;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Infrastructure;

internal sealed class InspectorProbe(ProbeContext c)
{
    internal Window Window => c.Window.SessionInspector ?? throw new InvalidOperationException("The session inspector is closed.");
    internal T Find<T>(Func<T, bool> match) where T : Control => Window.GetVisualDescendants().OfType<T>().First(match);
    internal bool HasText(string text) => Window.GetVisualDescendants().Any(control => control switch
    {
        TextBlock block => block.Text?.Contains(text) == true,
        TextBox box => box.Text?.Contains(text) == true,
        _ => false
    });
    internal Task Ready(string text) => WorkspaceProbe.WaitAsync(() => HasText(text));
    internal Task Click(string caption) => ClickVisible(Find<Button>(button => Equals(button.Content, caption)));
    internal Task Key(Key key) => c.KeyAsync(key, target: Window);

    internal async Task CheckSessionId(Guid sessionId, string valueId = "SessionInspector.sessionIdValue")
    {
        var value = Find<TextBlock>(text => text.GetValue(FeedbackTarget.IdProperty) == valueId);
        var copy = Find<Button>(button => AutomationProperties.GetName(button) == "Copy session ID");
        var icon = (PathIcon)copy.Content!;
        var copyGlyph = icon.Data;
        var expected = sessionId.ToString("D");
        Equal(expected, value.Text, "The session summary shows the full session ID");
        Check(copy.Bounds.Width <= 24 && copy.BorderThickness == default && Equals(copy.Background, Brushes.Transparent),
            "The copy button shows a compact icon without a border or background");
        var right = copy.TranslatePoint(new Point(copy.Bounds.Width, 0), Window)!.Value.X;
        Check(right <= Window.Bounds.Width && value.Bounds.Right <= copy.Bounds.Left, "The ID and copy action stay within the window");
        var clipboard = Window.Clipboard!;
        await clipboard.SetTextAsync("Previous clipboard text");
        await ClickVisible(copy);
        await WorkspaceProbe.WaitAsync(() => AutomationProperties.GetItemStatus(copy) == "Session ID copied");
        Check(icon.Data != copyGlyph, "The icon confirms that the ID was copied");
        Equal(expected, await clipboard.TryGetTextAsync(), "Clicking Copy places the exact ID on the clipboard");
        await WorkspaceProbe.WaitAsync(() => icon.Data == copyGlyph);
    }

    internal async Task CheckSessionIdFeedback(string buttonId = "SessionInspector.copySessionId")
    {
        var copy = Find<Button>(button => AutomationProperties.GetName(button) == "Copy session ID");
        copy.BringIntoView();
        await c.SettleAsync();
        var note = await FeedbackProbe.CommentAsync(c, Window, copy, Window.Title + ": Copy session ID");
        Equal(buttonId, note.Target.Id, "Feedback identifies the session ID copy button");
    }

    internal static TextBox ToolCallPayload(Window dialog, string name) => dialog.GetVisualDescendants().OfType<TextBox>()
        .Single(box => AutomationProperties.GetName(box) == name);

    internal static string? ToolCallField(Window dialog, string field) => dialog.GetVisualDescendants().OfType<SelectableTextBlock>()
        .Single(text => text.GetValue(FeedbackTarget.IdProperty) == $"SessionInspector.{field}").Text;

    internal static void CheckToolCallTabs(Window dialog)
    {
        var tabs = dialog.GetVisualDescendants().OfType<TabControl>().Single();
        Equal("Input,Output", string.Join(',', tabs.Items.OfType<TabItem>().Select(item => item.Header)),
            "The window shows the selected call's input and output");
        Check(!dialog.GetVisualDescendants().OfType<Button>().Any(button => Equals(button.Content, "Close")),
            "The tool call window uses the system close control");
    }

    internal static Task WaitForCancelledRead(AgentSessionFixture sessions)
    {
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sessions.ActivityReader = async (_, token) =>
        {
            using var stop = token.Register(() => cancelled.TrySetResult());
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("A cancelled read cannot return a report.");
        };
        return cancelled.Task;
    }

    private async Task ClickVisible(Control control)
    {
        control.BringIntoView();
        await c.SettleAsync();
        await c.ClickAsync(control, target: Window);
    }
}
