// @tests browse-agentic-skills, jump-to-name, sort-entries, open-other-panel, open-viewers
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Xcmd.Core.Skills;
using Xcmd.Infrastructure.AgentSkills;
using Xcmd.Probe.Infrastructure;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Scenarios;

public static class AgentSkillsScenarios
{
    public static IReadOnlyList<Scenario> All
    {
        get;
    } =
    [
        new("agentic-skills-discovery", "Global skill roots, plugin scope, exact package matching", async c =>
        {
            var home = new AgentSkillsFixture(c);
            home.Write(".agents/skills", "shared", "Same instructions.", "Same reference.");
            home.Write(".claude/skills", "shared", "Same instructions.", "Same reference.");
            home.Write(".junie/skills", "shared", "Same instructions.", "Same reference.");
            home.Write(".cloud/skills", "shared", "Same instructions.", "Different reference.");
            home.Write(".claude/skills/synced", "synced", "Claude-synced instructions.");
            home.Write(".config/opencode/skills", "config-skill", "Config instructions.");
            home.Write("workspace/.agents/skills", "project-skill", "Project instructions.");
            home.Write("codex-config/skills/.system", "bundled", "Bundled instructions.");
            home.Write("codex-config/plugins/cache/market/demo/1.9/skills", "old", "Old plugin version.");
            home.Write("codex-config/plugins/cache/market/demo/1.10/skills", "new", "New plugin version.");
            home.Write("installed-plugin/skills", "claude-plugin", "User plugin.");
            home.Write("project-plugin/skills", "project-plugin", "Project plugin.");
            home.RegisterClaudePlugin();
            home.Write(".junie/extensions/market/installed/skills", "junie-plugin", "Installed Junie extension.");
            home.Write(".junie/extensions/market/cached/skills", "cached-junie", "A cached extension without a user installation.");
            home.RegisterJunieExtension();

            var result = await new AgentSkills(home.Root, codexHome: Path.Combine(home.Root, "codex-config"))
                .ReadAsync(CancellationToken.None);
            Equal(0, result.UnreadableLocations, "Inventory diagnostics");
            Equal("bundled, claude-plugin, config-skill, junie-plugin, new, shared, shared, synced",
                string.Join(", ", result.Skills.Select(skill => skill.Name)), "User-level skills");
            var merged = result.Skills.Single(skill => skill.Locations.Count == 3);
            Equal("Claude, Junie, .agents", merged.AgentsText, "Identical packages list each detected location");
            Equal("~/.agents/skills, ~/.claude/skills, ~/.junie/skills", merged.SourceText, "The merged package keeps all sources");
            Equal("Junie", result.Skills.Single(skill => skill.Name == "junie-plugin").AgentsText, "Junie extension label");
            Equal(SkillSourceKind.Plugin, result.Skills.Single(skill => skill.Name == "junie-plugin").Locations[0].Kind, "Installed extension source");
            Equal(SkillSourceKind.BuiltIn, result.Skills.Single(skill => skill.Name == "bundled").Locations[0].Kind, "Codex system source");
            Equal(".cloud", result.Skills.Single(skill => skill.Locations[0].Source == "~/.cloud/skills").AgentsText,
                "A different reference file keeps a separate row");
        }),
        new("agentic-skills-panel", "Choose either source, view and locate a skill, refresh, and return", async c =>
        {
            var home = new AgentSkillsFixture(c);
            var codex = home.Write(".agents/skills", "alpha-codex", "Codex instructions.");
            var claude = home.Write(".claude/skills", "bravo-claude", "Claude instructions.");
            home.Write(".agents/skills", "charlie-shared", "Shared instructions.");
            home.Write(".claude/skills", "charlie-shared", "Shared instructions.");
            home.Write(".codex/skills", "charlie-shared", "Shared instructions.");
            home.Write(".junie/skills", "charlie-shared", "Shared instructions.");
            var left = c.Window.Left;
            var right = c.Window.Right;
            var leftCursor = left.Current?.Name;

            var table = await home.OpenAsync(Key.F1, left);
            Equal(3, table.ItemCount, "Identical instructions appear once");
            Check(AgentSessionFixture.Cell(table, 0, ".agents").IsVisible, "The shared folder has its own label");
            Check(AgentSessionFixture.Cell(table, 1, "Claude").IsVisible, "The Claude folder is labeled");
            Check(AgentSessionFixture.Cell(table, 2, "Claude, Codex, Junie, .agents").IsVisible, "Every installation is labeled");
            var sources = AgentSessionFixture.Cell(table, 2, "~/.agents/skills, ~/.claude/skills, ~/.codex/skills, ~/.junie/skills");
            Equal(4, (ToolTip.GetTip(sources) as string)?.Split('\n').Length, "All full paths are visible on hover");
            Check(!c.Window.CommandLine.IsEnabled, "Commands cannot run in a virtual panel");
            await c.ScreenshotAsync("agentic-skills");
            c.Window.Width = c.Window.MinWidth;
            c.Window.SetScaleForTest(1.5);
            await c.ScreenshotAsync("agentic-skills-narrow-150");
            c.Window.SetScaleForTest(1);
            c.Window.Width = 1280;

            var note = await FeedbackProbe.CommentAsync(c, c.Window, sources, "left: " + sources.Text);
            Equal("AgentSkillsView.cell", note.Target.Id, "The skill source cell has a feedback target");
            await c.KeyAsync(Key.F3);
            Equal(codex, c.Window.Viewer?.Reader.CurrentPath, "F3 opens the real SKILL.md");
            c.Window.Viewer!.Close();
            left.FocusCurrent();
            await c.KeyAsync(Key.Right, RawInputModifiers.Control);
            Equal(codex, right.Current?.Entry.FullPath, "Ctrl+Right selects the instructions in the right folder");
            Equal(left, c.Window.ActivePanel, "Locate keeps the source active");

            await c.KeyAsync(Key.Down);
            home.Write(".cloud/skills", "added", "Added after opening.");
            await c.KeyAsync(Key.R, RawInputModifiers.Control);
            Equal(4, table.ItemCount, "Refresh finds newly installed skills");
            Equal(claude, (table.SelectedItem as AgentSkill)?.FilePath, "Refresh preserves the selected skill");
            await c.KeyAsync(Key.Escape);
            Equal(leftCursor, left.Current?.Name, "Escape restores the file cursor");
            Check(c.Window.CommandLine.IsEnabled, "Command line returns with the file panel");

            await home.OpenAsync(Key.F2, right);
            await c.KeyAsync(Key.Home);
            await c.KeyAsync(Key.Down);
            await c.KeyAsync(Key.Left, RawInputModifiers.Control);
            Equal(codex, left.Current?.Entry.FullPath, "Ctrl+Left selects the instructions in the left folder");
            await c.KeyAsync(Key.Tab);
            Equal(left, c.Window.ActivePanel, "Tab still switches panels");
        }),
        new("agentic-skills-alt-search", "Alt name search, physical keys, and cycling same-named packages", async c =>
        {
            var home = new AgentSkillsFixture(c);
            home.Write(".agents/skills", "alpha", "First skill.");
            var codex = home.Write(".agents/skills", "test", "Codex variant.");
            var claude = home.Write(".claude/skills", "test", "Claude variant.");
            var table = await home.OpenAsync(Key.F2, c.Window.Right);
            await c.KeyAsync(Key.T, RawInputModifiers.Alt);
            await c.TextAsync("t");
            await c.TextAsync("est");
            Equal("test", c.Window.NameSearchPrefix, "Plain letters continue the Alt search");
            Equal(codex, (table.SelectedItem as AgentSkill)?.FilePath, "Alt and letters jump to the first matching skill");
            Equal(3, table.ItemCount, "Name search keeps the whole list");
            Check(table.IsKeyboardFocusWithin && !c.Window.IsMenuOpen, "Alt search keeps focus in the skills panel");
            await c.ScreenshotAsync("skill-name-search");

            await c.KeyAsync(Key.Down);
            Equal(claude, (table.SelectedItem as AgentSkill)?.FilePath, "Down reaches the other skill with the same name");
            await c.KeyAsync(Key.Up);
            Equal(codex, (table.SelectedItem as AgentSkill)?.FilePath, "Up returns to the first skill");
            await c.KeyAsync(Key.Escape);
            Check(!c.Window.IsNameSearchActive && c.Window.Right.ShowsSpecialSource, "Escape clears search and keeps skills open");

            await c.KeyAsync(Key.Home);
            using var layouts = new KeyboardLayoutFixture();
            await c.KeyAsync(Key.LeftAlt, RawInputModifiers.Alt);
            c.Input.KeyDown(Key.T, RawInputModifiers.Alt, PhysicalKey.T, "е");
            c.Input.KeyUp(Key.T, RawInputModifiers.Alt, PhysicalKey.T, "е");
            await c.SettleAsync();
            Equal(codex, (table.SelectedItem as AgentSkill)?.FilePath, "The same physical key finds the skill with a Russian layout");
            await c.KeyAsync(Key.Tab);
            Check(!c.Window.IsNameSearchActive && c.Window.ActivePanel == c.Window.Left, "Tab clears search and switches panels");
        }),
        new("agentic-skills-column-sorting", "Clickable headers sort all three columns and preserve selection", async c =>
        {
            var home = new AgentSkillsFixture(c);
            var alpha = home.Write(".agents/skills", "alpha", "Codex skill.");
            home.Write(".claude/skills", "bravo", "Claude skill.");
            home.Write(".cloud/skills", "charlie", "Other skill.");
            var table = await home.OpenAsync(Key.F1, c.Window.Left);
            var name = AgentSkillsFixture.SortHeader(table, "Name");
            var agents = AgentSkillsFixture.SortHeader(table, "Agents");
            var source = AgentSkillsFixture.SortHeader(table, "Source");
            Equal("Skill  ↑", name.Content, "Initial name sort is visible");
            await c.ClickAsync(name);
            Equal("charlie, bravo, alpha", AgentSkillsFixture.Names(table), "Clicking the current header reverses the order");
            Equal("Skill  ↓", name.Content, "Descending indicator");
            await c.ClickAsync(agents);
            Equal("alpha, charlie, bravo", AgentSkillsFixture.Names(table), "The Agents header sorts by the visible label");
            Equal("Agents  ↑", agents.Content, "The indicator follows the active column");
            await c.ClickAsync(source);
            Equal("alpha, bravo, charlie", AgentSkillsFixture.Names(table), "The Source header sorts by source");
            await c.ClickAsync(source);
            Equal("charlie, bravo, alpha", AgentSkillsFixture.Names(table), "Source sort reverses on the second click");
            Equal(alpha, (table.SelectedItem as AgentSkill)?.FilePath, "Sorting keeps the selected skill");
            Check(table.IsKeyboardFocusWithin, "Sorting keeps the keyboard in the list");
            await c.KeyAsync(Key.R, RawInputModifiers.Control);
            Equal("charlie, bravo, alpha", AgentSkillsFixture.Names(table), "Refresh preserves the column and direction");
            await c.ScreenshotAsync("skill-column-sort");
        }),
        new("agentic-skills-live-filter", "The opposite panel edits live filters while skills remain visible", async c =>
        {
            var home = new AgentSkillsFixture(c);
            home.Write(".agents/skills", "alpha-shared", "Shared reference.");
            var claude = home.Write(".claude/skills", "alpha-shared", "Shared reference.");
            home.Write(".claude/skills", "alpha-single", "Single Claude skill.");
            home.Write(".codex/skills", "beta-codex", "Single Codex skill.");
            home.Write(".junie/skills", "gamma-junie", "Junie source.");
            home.Write(".codex/skills/.system", "system-codex", "Built-in Codex skill.");
            home.Write("installed-plugin/skills", "plugin-claude", "Claude plugin.");
            home.RegisterClaudePlugin();
            var table = await home.OpenAsync(Key.F2, c.Window.Right);
            var filter = await home.OpenFilterAsync();
            Check(c.Window.FileSearch.Window == null && !c.Window.HasOpenDialog, "Alt+F7 opens an embedded filter");
            Check(!c.Window.Left.IsVisible && table.IsEffectivelyVisible, "The filter takes the left panel and keeps the right list visible");
            Equal(Grid.GetColumn(c.Window.Left), Grid.GetColumn((Control)filter.GetVisualParent()!), "The filter occupies the left column");
            Check(!filter.GetVisualDescendants().OfType<ComboBox>().Any(), "Filter choices are visible without dropdowns");
            await c.TextAsync("alpha");
            Equal("alpha-shared, alpha-single", AgentSkillsFixture.Names(table), "Typing immediately narrows the skill list");
            await home.ClearFilterAsync(filter);
            await home.ChooseAgentAsync(filter, "Claude");
            Equal("alpha-shared, alpha-single, plugin-claude", AgentSkillsFixture.Names(table), "Agent changes apply immediately");
            await home.ChooseAgentAsync(filter, "Junie");
            Equal("alpha-shared, alpha-single, gamma-junie, plugin-claude", AgentSkillsFixture.Names(table), "Agent checkboxes combine");
            Check(FeedbackProbe.Text(c.Window, "Matches: 4 of 6").IsVisible, "The live count matches the skills list");
            await home.ChooseSourceAsync(filter, "Personal.Claude");
            Equal("alpha-shared, alpha-single", AgentSkillsFixture.Names(table), "Source changes apply immediately");
            await c.ClickAsync(AgentSkillsFixture.Control<RadioButton>(filter, "SkillCopiesMultiple"));
            Equal("alpha-shared", AgentSkillsFixture.Names(table), "Copy count changes apply immediately");
            await c.ScreenshotAsync("live-skill-filter");
            c.Window.Width = c.Window.MinWidth;
            c.Window.SetScaleForTest(1.5);
            await c.ScreenshotAsync("live-skill-filter-narrow-150");
            c.Window.SetScaleForTest(1);
            c.Window.Width = 1280;

            var sourceLabel = FeedbackProbe.Text(c.Window, "Source types");
            var note = await FeedbackProbe.CommentAsync(c, c.Window, sourceLabel, "Source types");
            Equal("SkillFilterDialog.sectionTitle", note.Target.Id, "The embedded filter keeps its feedback target");
            await home.CloseFilterAsync(filter);
            Check(c.Window.ActiveSkillFilter == null && c.Window.Left.IsVisible && table.IsKeyboardFocusWithin,
                "Close restores the panel and focuses the skill list");
            Equal("alpha-shared", AgentSkillsFixture.Names(table), "Closing the filter keeps its conditions");
            await home.OpenFilterAsync();
            await c.KeyAsync(Key.R, RawInputModifiers.Control);
            Check(c.Window.ActiveSkillFilter != null, "Refresh keeps the filter editor open");
            Equal("alpha-shared", AgentSkillsFixture.Names(table), "Refresh preserves filters");
            await c.KeyAsync(Key.F3);
            Equal(claude, c.Window.Viewer?.Reader.CurrentPath, "F3 uses the same source copy");
            c.Window.Viewer!.Close();
            c.Window.Right.FocusCurrent();
            await c.KeyAsync(Key.Left, RawInputModifiers.Control);
            Check(c.Window.ActiveSkillFilter == null && c.Window.Left.IsVisible, "Locate reveals the folder by closing the filter editor");
            Equal(claude, c.Window.Left.Current?.Entry.FullPath, "Locate uses the copy from the selected source");
            await c.KeyAsync(Key.Escape);
            Equal(6, table.ItemCount, "Escape clears an active filter with the editor closed");
            await c.KeyAsync(Key.Escape);
            Check(!c.Window.Right.ShowsSpecialSource, "The next Escape returns to files");
        }),
        new("agentic-skills-source-tree", "Group filters select built-in, personal and plugin sources without listing every plugin", async c =>
        {
            var home = new AgentSkillsFixture(c);
            home.Write(".codex/skills/.system", "bundled", "Bundled skill.");
            home.Write(".claude/skills", "bundled", "Bundled skill.");
            home.Write(".junie/skills", "personal", "Personal skill.");
            home.Write("installed-plugin/skills", "claude-plugin", "Claude plugin.");
            home.RegisterClaudePlugin();
            home.Write(".codex/plugins/cache/market/demo/1.0/skills", "codex-plugin", "Codex plugin.");
            home.Write(".codex/plugins/cache/market/extra/1.0/skills", "other-plugin", "Second Codex plugin.");
            var table = await home.OpenAsync(Key.F1, c.Window.Left);

            var filter = await home.OpenFilterAsync();
            await home.ChooseSourceWithKeyboardAsync(filter, "BuiltIn.Codex");
            await home.ChooseAgentAsync(filter, "Claude");
            Equal(0, table.ItemCount, "Agent and source must match the same installation of a merged skill");

            await home.ChooseAgentAsync(filter, "Claude");
            Equal("bundled", AgentSkillsFixture.Names(table), "Built-in Codex is selectable under its source group");

            await home.ClearFilterAsync(filter);
            await home.ChooseSourceAsync(filter, "Plugin");
            Equal("claude-plugin, codex-plugin, other-plugin", AgentSkillsFixture.Names(table), "A group includes all its providers");
            await home.ChooseSourceAsync(filter, "Plugin.Codex");
            Equal("claude-plugin", AgentSkillsFixture.Names(table), "Unchecking a provider leaves the rest of the group checked");

            await home.ClearFilterAsync(filter);
            await home.ChooseSourceAsync(filter, "Personal");
            Equal("bundled, personal", AgentSkillsFixture.Names(table), "Personal folders can be selected as a group");
        }),
        new("agentic-skills-filter-escape", "Escape clears the visible filter, then restores both file panels", async c =>
        {
            var home = new AgentSkillsFixture(c);
            home.Write(".codex/skills", "alpha", "First skill.");
            home.Write(".junie/skills", "beta", "Second skill.");
            var originalCursor = c.Window.Right.Current?.Name;
            var table = await home.OpenAsync(Key.F1, c.Window.Left);
            var filter = await home.OpenFilterAsync();
            Equal(Grid.GetColumn(c.Window.Right), Grid.GetColumn((Control)filter.GetVisualParent()!), "The filter occupies the right column");
            var query = AgentSkillsFixture.Control<TextBox>(filter, "SkillFilterName");
            await c.KeyAsync(Key.Tab, RawInputModifiers.Shift);
            Check(table.IsKeyboardFocusWithin, "Shift+Tab from the query focuses the skill list");
            await c.KeyAsync(Key.Tab);
            Check(query.IsKeyboardFocusWithin, "Tab from the list focuses the query");
            await c.TextAsync("missing");
            Equal(0, table.ItemCount, "The list updates even when no skill matches");
            c.Input.KeyDown(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            c.Input.KeyDown(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            c.Input.KeyUp(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            await c.SettleAsync();
            Equal(2, table.ItemCount, "Escape clears an active filter");
            Equal("", query.Text, "The open editor reflects the cleared filter");
            Check(filter.IsEffectivelyVisible && query.IsKeyboardFocusWithin, "Holding Escape keeps the editor open after clearing");
            await c.KeyAsync(Key.Escape);
            Check(c.Window.ActiveSkillFilter == null && !c.Window.Left.ShowsSpecialSource && c.Window.Right.IsVisible,
                "A second press restores both file panels");
            Equal(originalCursor, c.Window.Right.Current?.Name, "The covered panel keeps its cursor");
        })
    ];
}
