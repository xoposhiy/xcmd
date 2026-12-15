// @tests mark-entries
using Avalonia.Input;
using Xcmd.Probe.Infrastructure;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Scenarios;

public static class RangeAndFeedbackScenarios
{
    public static IReadOnlyList<Scenario> All
    {
        get;
    } =
    [
        new("range-toggle-boundaries", "UC20; Repeat a Shift boundary range to remove marks", async c =>
        {
            foreach (var key in new[] { Key.End, Key.Home })
            {
                await c.KeyAsync(Key.Escape); await c.SelectAsync("alpha.txt");
                await c.KeyAsync(key, RawInputModifiers.Shift);
                Check(c.Window.Left.SelectedNames().Length > 1, "Shift boundary navigation marks a range.");
                var cursor = c.Window.Left.Current?.Name;
                await c.KeyAsync(key, RawInputModifiers.Shift);
                Equal(0, c.Window.Left.SelectedNames().Length, "Repeating the same boundary gesture removes the range");
                Equal(cursor, c.Window.Left.Current?.Name, "Toggling at a boundary keeps the cursor");
                Check(!c.Window.Left.Rows.Single(row => row.Entry.IsParent).IsMarked, "Ranges never mark the parent entry.");
            }
            await c.KeyAsync(Key.Escape); await c.SelectAsync("folder1"); await c.KeyAsync(Key.Down, RawInputModifiers.Shift);
            await c.SelectAsync("alpha.txt"); await c.KeyAsync(Key.End, RawInputModifiers.Shift);
            var range = c.Window.Left.SelectedNames().Where(name => name != "folder1").ToArray();
            await c.SelectAsync("alpha.txt"); await c.KeyAsync(Key.End, RawInputModifiers.Shift);
            Check(c.Window.Left.SelectedNames().SequenceEqual(new[] { "folder1" }), "Repeating a marked range keeps marks outside it.");
            Check(range.Length > 1, "The test removes a range with several files.");
        }),
        new("range-toggle-pages", "UC20; Repeat a page range to remove marks and fill a partial range", async c =>
        {
            for (var index = 0; index < 80; index++) c.AddFile($"page-{index:D3}.txt", "range");
            await c.Window.Left.LoadAsync(c.LeftPath); c.Window.Height = 450;
            foreach (var (key, start, back) in new[] { (Key.PageDown, Key.Home, Key.PageUp), (Key.PageUp, Key.End, Key.PageDown) })
            {
                await c.KeyAsync(Key.Escape); await c.KeyAsync(start);
                var source = c.Window.Left.Current?.Name;
                await c.KeyAsync(key, RawInputModifiers.Shift);
                var range = c.Window.Left.SelectedNames().Order().ToArray();
                Check(range.Length > 1, "Shift page navigation marks more than one file.");
                await c.KeyAsync(back); Equal(source, c.Window.Left.Current?.Name, "Plain page navigation returns to the range source");
                Check(c.Window.Left.SelectedNames().Order().SequenceEqual(range), "Plain page navigation preserves the range.");
                await c.KeyAsync(key, RawInputModifiers.Shift);
                Equal(0, c.Window.Left.SelectedNames().Length, "Marking the same page again removes its marks");
            }
            await c.KeyAsync(Key.Escape); await c.SelectAsync("alpha.txt");
            await c.KeyAsync(Key.Down, RawInputModifiers.Shift); await c.KeyAsync(Key.Up);
            await c.KeyAsync(Key.End, RawInputModifiers.Shift);
            Check(c.Window.Left.Rows.Where(row => string.CompareOrdinal(row.Name, "page-000.txt") >= 0).All(row => row.IsMarked), "A partial range fills its missing marks.");
            await c.KeyAsync(Key.End, RawInputModifiers.Shift);
            Equal(0, c.Window.Left.SelectedNames().Length, "Repeating a filled range removes its marks");
        }),
    ];
}
