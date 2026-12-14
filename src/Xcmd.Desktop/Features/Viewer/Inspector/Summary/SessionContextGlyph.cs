// @implements agent-session-turns-spending, agent-session-file-actions, agent-session-file-spending
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Viewer.Inspector.Presentation;

namespace Xcmd.Desktop.Features.Viewer.Inspector.Summary;

internal sealed class SessionContextGlyph : Control
{
    internal const int GraphWidth = 124;
    private const double CenterY = 14;
    private const double BarHeight = 10;
    private const int BarGap = 15;
    private const double BarLength = 45;
    private const double MaxRadius = 12;
    private static readonly IPen Axis = new Pen(InspectorStyle.GridLine);
    internal static readonly IBrush Read = Brush.Parse("#6FA6E4");
    internal static readonly IBrush Write = Brush.Parse("#E8A660");
    internal static readonly IBrush Other = UiPalette.Text;
    internal static readonly IBrush Failure = Brush.Parse("#FF7B72");

    private readonly SessionContextByAction tokens;
    private readonly double scale;
    private readonly double minimumCircleRadius;

    internal SessionContextGlyph(SessionContextByAction tokens, double scale, string? tooltip = null, double minimumCircleRadius = 0)
    {
        this.tokens = tokens;
        this.scale = scale;
        this.minimumCircleRadius = minimumCircleRadius;
        Width = GraphWidth;
        Height = 2 * CenterY;
        VerticalAlignment = VerticalAlignment.Center;

        var description = tooltip ?? Describe(tokens);
        AutomationProperties.SetName(this, description);
        ToolTip.SetTip(this, InspectorStyle.TooltipText("SessionActivity.contextGlyphHelp", description, 420));
    }

    internal static double ScaleFor(IEnumerable<SessionContextByAction> charts)
    {
        var largest = charts.Select(tokens => Math.Max(
            (double)Math.Max(tokens.Read, tokens.Write) / (BarLength * BarHeight),
            (double)tokens.Other / (Math.PI * MaxRadius * MaxRadius))).DefaultIfEmpty().Max();
        return largest > 0 ? 1 / largest : 0;
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var center = Width / 2;
        var read = Math.Min(BarLength, Area(tokens.Read) / BarHeight);
        var write = Math.Min(BarLength, Area(tokens.Write) / BarHeight);
        var top = CenterY - BarHeight / 2;
        context.FillRectangle(Read, new Rect(center - BarGap - read, top, read, BarHeight));
        context.FillRectangle(Write, new Rect(center + BarGap, top, write, BarHeight));
        context.DrawLine(Axis, new Point(center, 0), new Point(center, Height));
        var radius = Math.Max(minimumCircleRadius, Math.Sqrt(Area(tokens.Other) / Math.PI));
        if (radius > 0)
            context.DrawEllipse(Other, null, new Point(center, CenterY), radius, radius);
    }

    private double Area(decimal amount) => (double)amount * scale;

    internal static string Describe(SessionContextByAction tokens, bool barsOnly = false)
    {
        string Amount(decimal value) => SessionActivityHeader.CompactNumber(value);
        var other = barsOnly ? "" : $" · Other {Amount(tokens.Other)}";
        return $"{Amount(tokens.Total)} added context tokens · Read {Amount(tokens.Read)}{other} · Write {Amount(tokens.Write)}";
    }
}
