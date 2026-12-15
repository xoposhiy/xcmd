// @implements agent-session-turns-spending
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Xcmd.Desktop.Features.Viewer.Inspector.Activity;

/// <summary>Selects a range of trace rows when the user drags the mouse over them.</summary>
internal sealed class TraceDragSelection
{
    private readonly ListBox rows;
    private readonly Func<object?, bool> canSelect;
    private readonly Action<Action> changeSelection;
    private readonly Action released;
    private int anchor = -1;
    private int end = -1;
    private Point origin;

    internal bool IsPressed => anchor >= 0;

    /// <param name="canSelect">Tells whether a row item can be part of the selected range.</param>
    /// <param name="changeSelection">Runs a selection change as one update of the list.</param>
    /// <param name="released">Runs after the mouse button is released or the drag stops.</param>
    internal TraceDragSelection(ListBox rows, Func<object?, bool> canSelect, Action<Action> changeSelection, Action released)
    {
        this.rows = rows;
        this.canSelect = canSelect;
        this.changeSelection = changeSelection;
        this.released = released;
        rows.AddHandler(InputElement.PointerPressedEvent, Start, RoutingStrategies.Tunnel);
        rows.AddHandler(InputElement.PointerMovedEvent, Move, RoutingStrategies.Tunnel);
        rows.AddHandler(InputElement.PointerReleasedEvent, End, RoutingStrategies.Tunnel);
        rows.PointerCaptureLost += (_, e) => { if (ReferenceEquals(e.Source, rows)) Reset(); };
    }

    private void Start(object? sender, PointerPressedEventArgs e)
    {
        if (e.Pointer.Type != PointerType.Mouse || e.KeyModifiers != KeyModifiers.None ||
            !e.GetCurrentPoint(rows).Properties.IsLeftButtonPressed || e.Source is not Visual source ||
            source.FindAncestorOfType<Button>(includeSelf: true) != null)
            return;
        anchor = RowIndex(source);
        origin = e.GetPosition(rows);
    }

    private int RowIndex(Visual? source) =>
        source?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { Content: not null } item ? rows.IndexFromContainer(item) : -1;

    private void Move(object? sender, PointerEventArgs e)
    {
        if (anchor < 0 || !e.GetCurrentPoint(rows).Properties.IsLeftButtonPressed)
            return;
        var point = e.GetPosition(rows);
        if (end < 0 && Math.Abs(point.Y - origin.Y) < 4)
            return;
        var current = RowIndex(rows.InputHitTest(point) as Visual);
        if (current < 0 || current == end)
            return;
        if (end < 0)
            e.Pointer.Capture(rows);
        end = current;
        changeSelection(SelectRange);
        e.Handled = true;
    }

    private void SelectRange()
    {
        rows.Selection.Clear();
        rows.Selection.Select(anchor);
        for (var index = Math.Min(anchor, end); index <= Math.Max(anchor, end); index++)
            if (canSelect(rows.Items[index]))
                rows.Selection.Select(index);
    }

    private void End(object? sender, PointerReleasedEventArgs e)
    {
        var dragging = end >= 0;
        Reset();
        if (!dragging)
            return;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void Reset()
    {
        var wasPressed = anchor >= 0;
        anchor = end = -1;
        if (wasPressed)
            released();
    }
}
