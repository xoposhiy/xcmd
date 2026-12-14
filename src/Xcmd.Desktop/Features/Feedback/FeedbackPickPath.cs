// @implements report-control
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Xcmd.Infrastructure.Feedback;

namespace Xcmd.Desktop.Features.Feedback;

internal sealed class FeedbackPickPath(Window window, Control root, Canvas overlay)
{
    private Control? leaf;
    private Control? selected;

    public Control? HitTest(Point point)
    {
        var hit = window.GetVisualsAt(point, visual => visual.IsVisible && visual != overlay)
            .OfType<Control>().FirstOrDefault(control => control == root || root.IsVisualAncestorOf(control) ||
                control.FindAncestorOfType<OverlayPopupHost>() != null);
        return FeedbackControl.FindTarget(hit);
    }

    private static IEnumerable<Control> Controls(Control target) =>
        FeedbackTarget.Ancestors(target).Where(control => control == target ||
            control.GetValue(FeedbackTarget.IdProperty) != null && control.IsEffectivelyVisible &&
            control.Bounds.Width > 0 && control.Bounds.Height > 0).DistinctBy(FeedbackTarget.Id);

    public Control? At(Point point, int direction = 0)
    {
        var target = HitTest(point);
        if (leaf != target)
            selected = leaf = target;
        if (target == null || direction == 0 && selected == leaf)
            return target;
        var path = Controls(target).ToArray();
        var index = Math.Max(0, Array.IndexOf(path, selected));
        return selected = path[Math.Clamp(index + direction, 0, path.Length - 1)];
    }

    public Control? RequestedAt(Point point, string? ancestorId)
    {
        var target = HitTest(point);
        return target == null || ancestorId == null ? target :
            Controls(target).Skip(1).FirstOrDefault(control => FeedbackTarget.Id(control) == ancestorId);
    }

    public PointTakenTarget[] Preview(Point point, bool includeAncestors, bool picking)
    {
        if (includeAncestors)
            return HitTest(point) is { } target ? Controls(target).Select(Describe).ToArray() : [];
        var current = HitTest(point);
        if (picking && current != null && current == leaf && selected != leaf && Controls(current).Contains(selected))
            current = selected;
        return current == null ? [] : [Describe(current)];
    }

    private static PointTakenTarget Describe(Control target)
    {
        var start = target.PointToScreen(default);
        var end = target.PointToScreen(new Point(target.Bounds.Width, target.Bounds.Height));
        return new(FeedbackTarget.Id(target), new(start.X, start.Y, end.X - start.X, end.Y - start.Y));
    }

    public void Clear() => selected = leaf = null;
}
