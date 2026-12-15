// @implements agent-session-overview
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Xcmd.Desktop.Features.Viewer.Inspector.Presentation;

/// <summary>A small button that copies the session ID and shows the result on its icon for a moment.</summary>
internal sealed class SessionIdCopyButton
{
    private const string CopyLabel = "Copy session ID";
    private static readonly Geometry CopyGlyph = Geometry.Parse("M 1,1 H 10 V 2.5 H 2.5 V 11 H 1 Z M 5,4 H 15 V 15 H 5 Z M 6.5,5.5 V 13.5 H 13.5 V 5.5 Z");
    private static readonly Geometry CopiedGlyph = Geometry.Parse("M 1,7 L 2.5,5.5 L 6,9 L 13,2 L 14.5,3.5 L 6,12 Z");
    private static readonly Geometry ErrorGlyph = Geometry.Parse("M 6,1 H 8 V 10 H 6 Z M 6,12 H 8 V 14 H 6 Z");
    private readonly string sessionId;
    private readonly PathIcon icon;
    private IDisposable? resetIcon;

    internal Button Button
    {
        get;
    }

    internal SessionIdCopyButton([FeedbackId] string buttonId, [FeedbackId] string iconId, string sessionId)
    {
        this.sessionId = sessionId;
        icon = new PathIcon { Data = CopyGlyph, Width = 14, Height = 14 }.WithFeedbackId(iconId);
        Button = new Button
        {
            Content = icon,
            Width = 24,
            Height = 22,
            MinHeight = 0,
            MinWidth = 0,
            Padding = default,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        }.WithFeedbackId(buttonId);
        Button.Classes.Add("quiet");
        AutomationProperties.SetName(Button, CopyLabel);
        ToolTip.SetTip(Button, CopyLabel);
        Button.Click += async (_, _) => await CopyAsync();
    }

    private async Task CopyAsync()
    {
        try
        {
            var clipboard = TopLevel.GetTopLevel(Button)?.Clipboard ?? throw new InvalidOperationException();
            await clipboard.SetTextAsync(sessionId);
            await clipboard.FlushAsync();
            ShowResult(CopiedGlyph, "Session ID copied");
        }
        catch (Exception error) when (error is System.Runtime.InteropServices.COMException or InvalidOperationException or NotSupportedException)
        {
            ShowResult(ErrorGlyph, "Could not copy the session ID");
        }
    }

    private void ShowResult(Geometry glyph, string message)
    {
        icon.Data = glyph;
        AutomationProperties.SetItemStatus(Button, message);
        ToolTip.SetTip(Button, message);
        resetIcon?.Dispose();
        resetIcon = DispatcherTimer.RunOnce(ResetIcon, TimeSpan.FromSeconds(1.2));
    }

    private void ResetIcon()
    {
        resetIcon = null;
        icon.Data = CopyGlyph;
        AutomationProperties.SetItemStatus(Button, "");
        ToolTip.SetTip(Button, CopyLabel);
    }
}
