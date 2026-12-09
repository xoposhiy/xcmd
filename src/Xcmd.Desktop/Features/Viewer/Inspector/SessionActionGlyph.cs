// @implements agent-session-turns-spending, agent-session-file-spending
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Xcmd.Core;

namespace Xcmd.Desktop.Features.Viewer;

internal sealed class SessionActionGlyph : Control
{
    internal static readonly IBrush Read = Brush.Parse("#6FA6E4");
    internal static readonly IBrush Run = Brush.Parse("#B496EA");
    internal static readonly IBrush Write = Brush.Parse("#E8A660");
    private static readonly IBrush Failure = Brush.Parse("#FF7B72");
    private static readonly IPen Axis = new Pen(InspectorStyle.GridLine);
    private static readonly IPen WaitingLine = new Pen(UiPalette.Secondary);
    private readonly SessionActionCounts counts;
    private readonly double scale;
    private readonly int maxRuns;
    private readonly bool faded;
    private readonly long? waiting;

    internal SessionActionGlyph(SessionActionCounts counts, int maxActions, int maxRuns = 1, bool faded = false, long? waiting = null)
    {
        this.counts = counts;
        this.maxRuns = maxRuns;
        this.faded = faded;
        this.waiting = waiting;
        scale = 50d / Math.Max(1, maxActions);
        Width = 124;
        Height = 18;
        var description = waiting.HasValue ? "Waiting " + InspectorStyle.Duration(waiting.Value)
            : $"{counts.Reads:N0} reads · {counts.Runs:N0} runs · {counts.Writes:N0} writes" +
                (counts.FailedRuns > 0 ? $" · {counts.FailedRuns:N0} failed runs" : "");
        AutomationProperties.SetName(this, description);
        ToolTip.SetTip(this, description);
    }

    public override void Render(DrawingContext context)
    {
        const double axis = 62;
        context.DrawLine(Axis, new Point(axis, 0), new Point(axis, Height));
        if (waiting is { } gap)
        {
            var width = Math.Min(120, gap / 60000d);
            context.DrawRectangle(UiPalette.Canvas, WaitingLine, new Rect(axis - width / 2, 7, width, 4));
            if (gap > 120 * 60000L) Arrow(context, 122, 1);
            return;
        }

        var read = Length(counts.Reads);
        var write = Length(counts.Writes);
        using (context.PushOpacity(faded ? 0.45 : 1))
        {
            context.FillRectangle(Read, new Rect(axis - 10 - read, 5, read, 8));
            context.FillRectangle(Write, new Rect(axis + 10, 5, write, 8));
            if (counts.Runs > 0)
            {
                var radius = 2 + 6 * Math.Sqrt((double)counts.Runs / Math.Max(1, maxRuns));
                context.DrawEllipse(counts.FailedRuns > 0 ? Failure : Run, null, new Point(axis, 9), radius, radius);
            }
        }
        if (counts.Reads * scale > 50) Arrow(context, 1, -1);
        if (counts.Writes * scale > 50) Arrow(context, 123, 1);
    }

    private double Length(int count) => count > 0 ? Math.Clamp(count * scale, 1, 50) : 0;

    private static void Arrow(DrawingContext context, double x, int direction)
    {
        var tip = new Point(x, 9);
        context.DrawLine(WaitingLine, new Point(x - direction * 3, 5), tip);
        context.DrawLine(WaitingLine, tip, new Point(x - direction * 3, 13));
    }
}
