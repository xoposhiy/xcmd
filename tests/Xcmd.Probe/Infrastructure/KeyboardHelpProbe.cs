// @tests discover-shortcuts
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Infrastructure;

public static class KeyboardHelpProbe
{
    public static Border Pane(ProbeContext c) => c.Window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "KeyboardHelp");
    public static TextBox Search(ProbeContext c) => Pane(c).GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "HelpSearch");
    public static Task OpenAsync(ProbeContext c) => c.KeyAsync(Key.H, RawInputModifiers.Control);

    public static StackPanel[] Sections(ProbeContext c) => Pane(c).GetVisualDescendants().OfType<StackPanel>()
        .Where(stack => stack.Name == "HelpSection" && stack.IsVisible).ToArray();

    public static string Title(StackPanel section) => section.Children.OfType<TextBlock>().Single().Text!;

    public static IEnumerable<(string Keys, string Action)> Entries(StackPanel section) =>
        section.Children.OfType<Border>().Where(row => row.IsVisible).Select(row =>
        {
            var pair = row.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text!).ToArray();
            return (pair[0], pair[1]);
        });

    public static async Task ReplaceQueryAsync(ProbeContext c, string query)
    {
        await c.KeyAsync(Key.A, RawInputModifiers.Control);
        if (query.Length == 0)
            await c.KeyAsync(Key.Back);
        else
            await c.TextAsync(query);
    }

    public static async Task<IReadOnlyDictionary<string, string>> ReadAsync(ProbeContext c, string sectionTitle)
    {
        await OpenAsync(c);
        Check(Pane(c).IsEffectivelyVisible, "Keyboard help is visible");
        Check(Search(c).IsFocused, "Help focuses its search field");
        await c.TextAsync(sectionTitle);
        var section = Sections(c).Single(s => Title(s) == sectionTitle);
        var entries = Entries(section).ToDictionary(entry => entry.Action, entry => entry.Keys);
        await c.KeyAsync(Key.Escape);
        Check(!Pane(c).IsVisible, "Escape closes help");
        return entries;
    }
}
