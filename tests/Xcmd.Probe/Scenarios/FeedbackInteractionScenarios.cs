// @tests report-control, report-highlighting, feedback-identity, inspect-working-changes
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Xcmd.Core.Repository;
using Xcmd.Desktop.Features.Viewer;
using Xcmd.Desktop.Shared.Ui;
using Xcmd.Probe.Infrastructure;
using static Xcmd.Probe.Infrastructure.FeedbackProbe;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Scenarios;

public static class FeedbackInteractionScenarios
{
    public static IReadOnlyList<Scenario> All
    {
        get;
    } =
    [
        new("feedback-connected-hover-outline", "Point Taken owns the hover outline while Xcmd handles input", async c =>
        {
            var window = OpenConnectedWindow(c);
            try
            {
                Check(window.Feedback.Connected, "Xcmd uses the Point Taken adapter");
                using var pick = new PointTakenProbe();
                await pick.BeginAsync(window);
                var file = (MenuItem)window.GetVisualDescendants().OfType<Menu>().Single().Items[0]!;
                await UseControlAsync(c, window, file);
                Check(window.IsMenuOpen && window.Feedback.IsPicking, "Ctrl+click opens File and keeps the picker active");
                var command = file.Items.OfType<MenuItem>().First();
                await NavigationFeedbackFixture.HoverAsync(c, command, window);
                var preview = await PointTakenProbe.PreviewAsync(window, command);
                Equal(FeedbackTarget.Id(command), preview.GetProperty("sourceId").GetString(), "Point Taken can preview a command in the open menu");
                await c.ClickAsync(command, target: window);
                var snapshot = await pick.FinishAsync();
                Equal(FeedbackTarget.Id(file), snapshot.GetProperty("actionPath")[0].GetProperty("sourceId").GetString(),
                    "Point Taken receives the action used to open the menu");
                Check(!window.IsMenuOpen, "Selecting a target closes the menu");
            }
            finally { await CloseConnectedWindowAsync(window); }
        }),
        new("feedback-connected-git-target-path", "Point Taken receives the control path and the current Git view for a panel target", async c =>
        {
            using var fixture = await GitHistoryFixture.CreateAsync(c.LeftPath);
            File.AppendAllText(Path.Combine(c.LeftPath, "alpha.txt"), "Working change\n");
            var window = OpenConnectedWindow(c);
            try
            {
                await window.InitializeAsync(c.LeftPath, c.RightPath);
                await c.KeyAsync(Key.L, RawInputModifiers.Control | RawInputModifiers.Alt, window);
                await WorkspaceProbe.WaitAsync(() => !window.IsBusy);
                await c.KeyAsync(Key.Enter, target: window);
                await WorkspaceProbe.WaitAsync(() => !window.IsBusy);
                var panel = window.Right;
                Equal("working", GitPath.Parse(panel.Session.DirectoryPath).Kind, "The right panel shows Working tree");
                window.UpdateLayout();
                var header = panel.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == panel.DisplayPath);
                using var pick = new PointTakenProbe();
                await pick.BeginAsync(window, header);
                var snapshot = await pick.FinishAsync();
                var target = snapshot.GetProperty("target");
                Equal("PanelView.path", target.GetProperty("sourceId").GetString(), "The target retains its stable source ID");
                Equal("right", target.GetProperty("scope").GetString(), "The target identifies the right panel");
                var sourcePath = target.GetProperty("sourcePath").EnumerateArray().Select(id => id.GetString()).ToArray();
                Check(sourcePath.TakeLast(6).SequenceEqual(new[] { "CommanderWindow.content.3", "PanelView.views", "PanelView.content", "PanelView.pathContainer", "PanelView.pathHeader", "PanelView.path" }),
                    "The source path runs from the panel through the header to the selected control");
                var context = snapshot.GetProperty("context");
                Equal("git", context.GetProperty("panelMode").GetString(), "The report identifies the panel as a Git view");
                Equal("working", context.GetProperty("gitView").GetString(), "The report identifies the Working tree view");
            }
            finally { await CloseConnectedWindowAsync(window); }
        }),
        new("feedback-connected-parent-selection", "Choose the same panel header from the tray or with the wheel and arrows in Xcmd", async c =>
        {
            var window = OpenConnectedWindow(c);
            try
            {
                await window.InitializeAsync(c.LeftPath, c.RightPath);
                window.SetScaleForTest(1.5);
                window.UpdateLayout();
                var left = window.Left.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == window.Left.DisplayPath);
                var right = window.Right.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == window.Right.DisplayPath);
                const string childId = "PanelView.path", parentId = "PanelView.pathHeader";
                var preview = await PointTakenProbe.PreviewAsync(window, right, includeAncestors: true);
                Equal(childId, preview.GetProperty("sourceId").GetString(), "Preview starts at the child");
                PointTakenProbe.CheckBounds(right, preview);
                var parents = preview.GetProperty("ancestors").EnumerateArray().ToArray();
                var ids = parents.Select(item => item.GetProperty("sourceId").GetString()).ToArray();
                Equal(parentId, ids[0], "The nearest parent comes first");
                Equal("CommanderWindow.root", ids[^1], "The path reaches the outermost identified control");
                Equal(ids.Length + 1, ids.Append(childId).Distinct().Count(), "Each level has a distinct ID");
                PointTakenProbe.CheckBounds((Control)right.Parent!, parents[0]);

                using var direct = new PointTakenProbe();
                await direct.BeginAsync(window, right, parentId);
                var target = (await direct.FinishAsync()).GetProperty("target");
                Equal(parentId, target.GetProperty("sourceId").GetString(), "The tray can capture a parent over its child");
                Equal("right", target.GetProperty("scope").GetString(), "The selected parent belongs to the panel under the pointer");

                using var keyboard = new PointTakenProbe();
                await keyboard.BeginAsync(window, right, ancestorId: "Missing.Parent");
                Check(window.Feedback.IsPicking, "A missing parent leaves the picker ready for input");
                var focus = window.FocusManager!.GetFocusedElement();
                for (var level = 0; level <= parents.Length; level++) PointTakenProbe.Wheel(window, right, 1);
                Equal(ids[^1], (await PointTakenProbe.PreviewAsync(window, right)).GetProperty("sourceId").GetString(), "Wheel up stops at the root");
                for (var level = 0; level <= parents.Length; level++) await c.KeyAsync(Key.Down, target: window);
                Equal(childId, (await PointTakenProbe.PreviewAsync(window, right)).GetProperty("sourceId").GetString(), "Down stops at the child");
                await c.KeyAsync(Key.Up, target: window);
                var highlighted = await PointTakenProbe.PreviewAsync(window, right);
                Equal(parentId, highlighted.GetProperty("sourceId").GetString(), "Up highlights the parent");
                PointTakenProbe.CheckBounds((Control)right.Parent!, highlighted);
                PointTakenProbe.Wheel(window, right, -1);
                Equal(childId, (await PointTakenProbe.PreviewAsync(window, right)).GetProperty("sourceId").GetString(), "Wheel down returns to the child");
                PointTakenProbe.Wheel(window, right, 1);
                await NavigationFeedbackFixture.HoverAsync(c, left, window);
                Equal(childId, (await PointTakenProbe.PreviewAsync(window, left)).GetProperty("sourceId").GetString(), "Moving to another instance resets the level");
                Equal(focus, window.FocusManager.GetFocusedElement(), "Choosing a level preserves focus");
                await c.KeyAsync(Key.Up, target: window);
                await c.ClickAsync(left, target: window);
                target = (await keyboard.FinishAsync()).GetProperty("target");
                Equal(parentId, target.GetProperty("sourceId").GetString(), "Click captures the highlighted parent");
                Equal("left", target.GetProperty("scope").GetString(), "The captured parent belongs to the new panel");
            }
            finally { await CloseConnectedWindowAsync(window); }
        }),
        new("feedback-connected-right-click", "Use a right click from the tray to open the reader menu and report a command", async c =>
        {
            var window = OpenConnectedWindow(c);
            try
            {
                await window.InitializeAsync(c.LeftPath, c.RightPath);
                window.Left.SelectRow(window.Left.Rows.Single(row => row.Name == "alpha.txt"));
                await c.KeyAsync(Key.Q, RawInputModifiers.Control, window);
                var text = window.GetVisualDescendants().OfType<FileViewer>().Single().TextContent;
                using var pick = new PointTakenProbe();
                await pick.BeginAsync(window, text, useRightButton: true);
                await c.SettleAsync();
                var menu = text.ContextMenu!;
                Check(menu.IsOpen && window.Feedback.IsPicking, "A direct right click opens the context menu and keeps picking");
                var copy = menu.Items.OfType<MenuItem>().Single(item => item.Name == "viewer.context-copy");
                await c.ClickAsync(copy, target: window);
                var snapshot = await pick.FinishAsync();
                Equal("Copy selection", snapshot.GetProperty("target").GetProperty("name").GetString(), "The menu command is captured");
                Equal(FeedbackTarget.Id(text), snapshot.GetProperty("actionPath")[0].GetProperty("sourceId").GetString(), "The report records the right-clicked control");
            }
            finally { await CloseConnectedWindowAsync(window); }
        }),
        new("feedback-connected-reader-selection", "Point Taken receives the selected source and syntax language", async c =>
        {
            c.AddFile("sample.cs", "public class Sample { string Value = \"beta 😀\"; }\n");
            var window = OpenConnectedWindow(c);
            try
            {
                await window.InitializeAsync(c.LeftPath, c.RightPath);
                window.Left.SelectRow(window.Left.Rows.Single(row => row.Name == "sample.cs"));
                await c.KeyAsync(Key.Q, RawInputModifiers.Control, window);
                var reader = window.GetVisualDescendants().OfType<FileViewer>().Single();
                await WorkspaceProbe.WaitAsync(() => !reader.IsLoading && reader.TextContent.Text?.Contains("beta 😀", StringComparison.Ordinal) == true);
                var text = reader.TextContent;
                text.Focus();
                const string selected = "beta 😀";
                text.SelectionStart = text.Text!.IndexOf(selected, StringComparison.Ordinal);
                text.SelectionEnd = text.SelectionStart + selected.Length;
                using var pick = new PointTakenProbe();
                await pick.BeginAsync(window);
                await c.ClickPartAsync(text, 0.05, 0.08, window);
                var snapshot = await pick.FinishAsync();
                Equal(FeedbackTarget.Id(text), snapshot.GetProperty("target").GetProperty("sourceId").GetString(), "Point Taken receives the reader text as the target");
                var context = snapshot.GetProperty("context");
                Equal(selected, context.GetProperty("selectedText").GetString(), "The report includes the current selection");
                Equal("C#", context.GetProperty("syntax").GetString(), "The report includes the active syntax language");
                Equal(selected, text.SelectedText, "Reporting preserves the reader selection");
            }
            finally { await CloseConnectedWindowAsync(window); }
        }),
        new("feedback-connected-modal-draft", "Selecting a target in a modal form preserves the unfinished input", async c =>
        {
            var window = OpenConnectedWindow(c);
            try
            {
                await window.InitializeAsync(c.LeftPath, c.RightPath);
                await c.KeyAsync(Key.F7, target: window);
                var dialog = window.ActiveDialog!;
                await c.TextAsync("unfinished folder", dialog);
                // Headless windows share one stub handle. On Windows the modal owner is disabled by the window manager.
                window.IsEnabled = false;
                using var pick = new PointTakenProbe();
                await pick.BeginAsync(dialog);
                await c.ClickAsync(dialog.Editor, target: dialog);
                var snapshot = await pick.FinishAsync();
                Equal(FeedbackTarget.Id(dialog.Editor), snapshot.GetProperty("target").GetProperty("sourceId").GetString(),
                    "Point Taken receives the form's editor as the target");
                Equal("unfinished folder", dialog.Editor.Text, "The form keeps the draft");
                Check(dialog.IsVisible && !Directory.Exists(Path.Combine(c.LeftPath, "unfinished folder")), "Selecting a target does not submit the form");
            }
            finally
            {
                window.IsEnabled = true;
                window.ActiveDialog?.Close();
                await CloseConnectedWindowAsync(window);
            }
        })
    ];
}
