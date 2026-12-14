// @implements agent-session-file-spending
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Xcmd.Core.Sessions;
using Xcmd.Desktop.Features.Viewer.Inspector.Presentation;

namespace Xcmd.Desktop.Features.Viewer.Inspector.Summary;

internal sealed class SessionFileContextGlyph : Control
{
    internal const int GraphWidth = 94;
    private const decimal FullWidthTokens = 10_000m;
    private const double BarLength = 45;
    private const double BarHeight = 10;
    private static readonly IPen Axis = new Pen(UiPalette.ControlBorder);
    private readonly SessionContextByAction tokens;

    internal SessionFileContextGlyph(SessionContextByAction tokens)
    {
        this.tokens = tokens;
        Width = GraphWidth;
        MinHeight = UiPalette.RowHeight;

        var description = SessionContextGlyph.Describe(tokens, barsOnly: true);
        AutomationProperties.SetName(this, description);
        ToolTip.SetTip(this, InspectorStyle.TooltipText("SessionActivity.fileGlyphHelp",
            description + "\nBars reach full width at 10K tokens. Larger amounts increase bar height.", 420));
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var center = Bounds.Width / 2;
        DrawBar(context, tokens.Read, center, read: true);
        DrawBar(context, tokens.Write, center, read: false);
        context.DrawLine(Axis, new Point(center, 0), new Point(center, Bounds.Height));
    }

    private void DrawBar(DrawingContext context, decimal amount, double center, bool read)
    {
        if (amount <= 0)
            return;
        var width = Math.Clamp(BarLength * (double)(amount / FullWidthTokens), 2, BarLength);
        var height = amount <= FullWidthTokens ? BarHeight
            : Bounds.Height - (Bounds.Height - BarHeight) * (double)(FullWidthTokens / amount);
        var left = read ? center - width : center;
        var top = (Bounds.Height - height) / 2;
        context.FillRectangle(read ? SessionContextGlyph.Read : SessionContextGlyph.Write, new Rect(left, top, width, height));
    }
}
