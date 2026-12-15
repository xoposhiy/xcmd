// @tests register-shortcuts, discover-shortcuts, navigate-panels, run-command
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Xcmd.Probe.Infrastructure;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Scenarios;

public static class MainKeyboardScenarios
{
    public static IReadOnlyList<Scenario> All
    {
        get;
    } =
    [
        new("main-keyboard-help-pane", "Keyboard help opens opposite the current panel and keeps both panels in place", async c =>
        {
            var help = KeyboardHelpProbe.Pane(c);
            Check(!help.IsVisible, "Help starts closed");
            var menu = c.Window.GetVisualDescendants().OfType<Menu>().Single(m => m.Name == "MainMenu");
            var helpMenu = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Help"));
            await c.ClickAsync(helpMenu);
            var command = helpMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Keyboard help"));
            Equal(new KeyGesture(Key.H, KeyModifiers.Control), command.InputGesture, "The Help menu shows the shortcut");
            await c.ClickAsync(command);
            Check(help.IsVisible, "The menu opens the same help pane");
            await c.KeyAsync(Key.Escape);
            await c.SelectAsync("alpha.txt");
            await c.KeyAsync(Key.Down, RawInputModifiers.Shift);
            foreach (var panel in new[] { c.Window.Left, c.Window.Right })
            {
                var other = c.Window.OppositePanel;
                var before = other.CaptureState();
                var cursor = panel.Current?.Name;
                var marks = panel.SelectedNames();
                await KeyboardHelpProbe.OpenAsync(c);
                Equal(Grid.GetColumn(other), Grid.GetColumn(help), "Help uses the other panel's column");
                Check(help.IsVisible && help.IsKeyboardFocusWithin, "Help takes keyboard focus");
                Check(KeyboardHelpProbe.Search(c).IsFocused, "Ctrl+H puts the caret in search");
                Equal("File actions", KeyboardHelpProbe.Title(KeyboardHelpProbe.Sections(c)[0]), "The file context appears first");
                var sections = KeyboardHelpProbe.Sections(c);
                Check(sections.Length > 1, "All topics share one scrollable list");
                var entries = sections.SelectMany(KeyboardHelpProbe.Entries).ToArray();
                Check(entries.Any(entry => entry.Keys == @"Ctrl+\"), "The drive root shortcut shows the key printed on the keyboard");
                Check(entries.Any(entry => entry.Keys == "Enter") && entries.Any(entry => entry.Keys.Contains("Ctrl+ё", StringComparison.Ordinal)), "Help shows Enter and the localized home shortcut");
                Equal(1, entries.Count(entry => entry.Keys.Contains("Alt+F1", StringComparison.Ordinal) || entry.Keys.Contains("Alt+F2", StringComparison.Ordinal)), "Both panel source shortcuts share one row");
                Check(entries.All(entry => entry.Keys != "View menu" && entry.Action != "Move one row" && entry.Action != "Move one page"), "Help omits menu-only entries and basic row and page movement");
                foreach (var scale in new[] { 1d, 1.5d })
                {
                    c.Window.Width = scale == 1 ? 1280 : 840;
                    c.Window.Height = scale == 1 ? 760 : 400;
                    c.Window.SetScaleForTest(scale);
                    await c.ScreenshotAsync($"keyboard-help-{panel.Id}-{scale * 100}");
                    var scroll = help.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Content is StackPanel { Name: "HelpEntries" });
                    Check(scroll.Extent.Width <= scroll.Viewport.Width + 1, "The topic fits the panel without horizontal scrolling");
                    await c.KeyAsync(Key.PageDown);
                    Check(scroll.Offset.Y > 0, "Page Down scrolls the topic without moving a file cursor");
                }
                await c.KeyAsync(Key.Delete);
                Check(c.Window.OperationDialog == null, "Reading help cannot delete a file");
                await c.KeyAsync(Key.Escape);
                Check(!help.IsVisible && panel.Table.IsKeyboardFocusWithin, "Escape closes help and restores focus");
                Equal(cursor, panel.Current?.Name, "The source cursor stays in place");
                Check(marks.SequenceEqual(panel.SelectedNames()), "Escape from help keeps file marks");
                var after = other.CaptureState();
                Equal(before.DirectoryPath, after.DirectoryPath, "Help preserves the other folder");
                Equal(before.Cursor, after.Cursor, "Help preserves the other cursor");
                await c.KeyAsync(Key.Tab);
            }
        }),
        new("main-keyboard-registered-sort", "Keyboard help and the Sort menu describe the shortcut that sorts the panel", async c =>
        {
            var help = await KeyboardHelpProbe.ReadAsync(c, "File selection, sorting and sizes");
            var gesture = KeyGesture.Parse(help["Sort by size"]);
            var menu = c.Window.GetVisualDescendants().OfType<Menu>().Single(m => m.Name == "MainMenu");
            var sort = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "Sort"));
            await c.ClickAsync(sort);
            var size = sort.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "Size"));
            Equal(gesture, size.InputGesture, "The menu advertises the binding shown in help");
            await c.ClickAsync(size);
            var first = c.Window.ActivePanel.Session.SortOrder;
            Equal(Xcmd.Core.Browsing.SortField.Size, first.Field, "The menu sorts by size");
            Equal(KeyModifiers.Control, gesture.KeyModifiers, "The shortcut uses Control");
            await c.KeyAsync(gesture.Key, RawInputModifiers.Control);
            var second = c.Window.ActivePanel.Session.SortOrder;
            Check(second.Field == first.Field && second != first, "The advertised shortcut reverses the same sort");
        }),
        new("main-keyboard-help-search", "Typing filters shortcuts across sections by key, action and topic", async c =>
        {
            await KeyboardHelpProbe.OpenAsync(c);
            var complete = KeyboardHelpProbe.Sections(c).Select(KeyboardHelpProbe.Title).ToArray();
            await c.TextAsync("f3");
            var matches = KeyboardHelpProbe.Sections(c);
            Check(matches.Any(s => KeyboardHelpProbe.Title(s) == "File actions") && matches.Any(s => KeyboardHelpProbe.Title(s) == "Agent sessions"),
                "A shortcut query finds results in several contexts");
            Check(matches.All(s => KeyboardHelpProbe.Entries(s).Any()) && matches.SelectMany(KeyboardHelpProbe.Entries)
                .All(e => e.Keys.Contains("F3", StringComparison.OrdinalIgnoreCase)), "Only matching rows and their headings remain");
            await KeyboardHelpProbe.ReplaceQueryAsync(c, "sHiFt+dOwN");
            var arrowMatches = KeyboardHelpProbe.Sections(c);
            var selection = KeyboardHelpProbe.Entries(arrowMatches.Single(s => KeyboardHelpProbe.Title(s) == "File selection, sorting and sizes")).Single();
            Check(arrowMatches.SelectMany(KeyboardHelpProbe.Entries).All(e => e.Keys.Contains("Shift+↓", StringComparison.OrdinalIgnoreCase)),
                "Only shortcuts with Shift+Down remain");
            Equal("Shift+↑ / Shift+↓", selection.Keys, "The arrow keys can be found by name");
            await KeyboardHelpProbe.ReplaceQueryAsync(c, "git changed files");
            Check(KeyboardHelpProbe.Sections(c).SelectMany(KeyboardHelpProbe.Entries).Any(e => e.Action.Contains("List changed files", StringComparison.Ordinal)),
                "A phrase can match both the topic and the action");
            await c.ScreenshotAsync("keyboard-help-search");
            await KeyboardHelpProbe.ReplaceQueryAsync(c, "absent-shortcut-123");
            Equal(0, KeyboardHelpProbe.Sections(c).Length, "An unmatched query hides all sections");
            Check(KeyboardHelpProbe.Pane(c).GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "No matching shortcuts" && t.IsEffectivelyVisible),
                "Help explains an empty result");
            await KeyboardHelpProbe.ReplaceQueryAsync(c, "");
            Check(complete.SequenceEqual(KeyboardHelpProbe.Sections(c).Select(KeyboardHelpProbe.Title)), "Clearing the field restores the whole list");
            await c.TextAsync("archive");
            await c.KeyAsync(Key.Escape);
            await KeyboardHelpProbe.OpenAsync(c);
            Equal("", KeyboardHelpProbe.Search(c).Text, "Help reopens ready for a new query");
            Check(complete.SequenceEqual(KeyboardHelpProbe.Sections(c).Select(KeyboardHelpProbe.Title)), "A new search starts with all sections");
        }),
        new("main-keyboard-help-switch-panels", "Tab closes a filtered help list and focuses the panel it covered", async c =>
        {
            await c.SelectAsync("destination.txt", c.Window.Right);
            await c.SelectAsync("alpha.txt", c.Window.Left);
            foreach (var modifiers in new[] { RawInputModifiers.None, RawInputModifiers.Shift })
            {
                var destination = c.Window.OppositePanel;
                var cursor = destination.Current?.Name;
                await KeyboardHelpProbe.OpenAsync(c);
                await c.TextAsync("copy");
                Check(KeyboardHelpProbe.Search(c).IsFocused, "The help search has focus before switching panels");
                await c.KeyAsync(Key.Tab, modifiers);
                Check(!KeyboardHelpProbe.Pane(c).IsVisible, "The panel switch closes help");
                Equal(destination, c.Window.ActivePanel, "The panel that help covered is now active");
                Check(destination.Table.IsKeyboardFocusWithin, "Keyboard input goes to the destination file list");
                Equal(cursor, destination.Current?.Name, "The destination cursor stays on the same file");
            }
        }),
        new("main-keyboard-help-focus", "Help restores the command draft and an open Quick View reader", async c =>
        {
            await c.TextAsync("draft");
            await KeyboardHelpProbe.ReadAsync(c, "Command line");
            Check(c.Window.CommandLine.HasKeyboardFocus, "Escape returns to the command editor");
            Equal("draft", c.Window.CommandLine.Editor.Text, "Closing help keeps the draft");
            await c.KeyAsync(Key.Escape);
            await c.SelectAsync("alpha.txt");
            await c.KeyAsync(Key.Q, RawInputModifiers.Control);
            await c.KeyAsync(Key.Tab, RawInputModifiers.Control);
            var reader = c.Window.FocusManager?.GetFocusedElement();
            await KeyboardHelpProbe.ReadAsync(c, "File viewer and Quick View");
            Equal(reader, c.Window.FocusManager?.GetFocusedElement(), "Closing help returns to the same preview control");
            await KeyboardHelpProbe.OpenAsync(c);
            await c.KeyAsync(Key.Tab);
            Check(!KeyboardHelpProbe.Pane(c).IsVisible && c.Window.Right.IsVisible && c.Window.Right.Table.IsKeyboardFocusWithin,
                "Tab from help over Quick View reveals and focuses the opposite file panel");
        }),
        new("main-keyboard-help-during-rename", "Switching panels from help leaves the file name intact", async c =>
        {
            await c.BeginRenameAsync("alpha.txt");
            await c.TextAsync("draft.txt");
            await KeyboardHelpProbe.OpenAsync(c);
            await c.KeyAsync(Key.Tab);
            Check(c.Window.Right.Table.IsKeyboardFocusWithin, "Tab in help focuses the opposite panel");
            Check(File.Exists(Path.Combine(c.LeftPath, "alpha.txt")), "Tab in help does not confirm the rename draft");
        }),
        new("main-keyboard-git-button", "Typing and Tab work after Git actions close or leave focus on the repository button", async c =>
        {
            await GitFixture.InitializeAsync(c.RightPath);
            try
            {
                await GitFixture.RefreshAsync(c.Window.Right.Git);
                await c.ClickAsync(c.Window.Right.Git.ActionsButton);
                await c.KeyAsync(Key.Escape);
                c.Window.Right.Git.ActionsButton.Focus();
                Check(c.Window.Right.Git.ActionsButton.IsKeyboardFocusWithin, "The reported button focus state is reproduced");
                await c.TextAsync("git status");
                Equal("git status", c.Window.CommandLine.Editor.Text, "Typing from the Git button reaches the command line once");
                Check(c.Window.CommandLine.HasKeyboardFocus, "Typing moves focus into the command line");
                Equal(c.Window.Right, c.Window.ActivePanel, "Typing keeps the repository's active panel");
                await c.KeyAsync(Key.Escape);
                foreach (var modifiers in new[] { RawInputModifiers.None, RawInputModifiers.Shift })
                {
                    c.Window.Activate(c.Window.Right);
                    c.Window.Right.Git.ActionsButton.Focus();
                    await c.KeyAsync(Key.Tab, modifiers);
                    Check(c.Window.ActivePanel == c.Window.Left && c.Window.Left.Table.IsKeyboardFocusWithin, "Tab switches panels instead of visiting controls");
                }
            }
            finally { GitFixture.AllowCleanup(c.RightPath); }
        }),
        new("main-keyboard-other-controls", "Main-window buttons do not trap typing or panel switching", async c =>
        {
            var button = c.Window.GetVisualDescendants().OfType<Button>().Single(control => control.Name == "leftHistory");
            Check(button.Focus(), "The History button accepts focus");
            await c.TextAsync("echo 日本語");
            Equal("echo 日本語", c.Window.CommandLine.Editor.Text, "Text from the History button reaches the command line");
            await c.KeyAsync(Key.Escape);
            button.Focus();
            await c.KeyAsync(Key.Tab);
            Check(c.Window.ActivePanel == c.Window.Right && c.Window.Right.Table.IsKeyboardFocusWithin, "Tab from the History button switches panels");
            await PriorityBatchProbe.CopyAsync(c, "alpha.txt");
            c.Window.OperationsView.ToggleDetails();
            await c.SettleAsync();
            Check(c.Window.OperationsView.IsKeyboardFocusWithin, "The operation list has keyboard focus");
            await c.KeyAsync(Key.Tab, RawInputModifiers.Shift);
            Check(c.Window.ActivePanel == c.Window.Left && c.Window.Left.Table.IsKeyboardFocusWithin, "Shift+Tab leaves operation controls for the other panel");
        })
    ];
}
