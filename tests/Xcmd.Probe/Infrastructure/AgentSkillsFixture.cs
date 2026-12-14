// @tests browse-agentic-skills
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Xcmd.Core.Skills;
using Xcmd.Desktop.Features.Panels;

namespace Xcmd.Probe.Infrastructure;

internal sealed class AgentSkillsFixture(ProbeContext context)
{
    internal static string Home(string outputPath) => Path.Combine(outputPath, "fixture", "skill-home");
    internal string Root => Home(context.OutputPath);

    internal string Write(string source, string name, string instructions, string? resource = null)
    {
        var folder = Path.GetFullPath(Path.Combine(Root, source, name));
        Directory.CreateDirectory(folder);
        var definition = Path.Combine(folder, "SKILL.md");
        File.WriteAllText(definition, $"---\nname: {name}\ndescription: Skill for the probe.\n---\n{instructions}\n");
        if (resource != null)
            File.WriteAllText(Path.Combine(folder, "reference.txt"), resource);
        return definition;
    }

    internal void RegisterClaudePlugin()
    {
        var path = Path.Combine(Root, ".claude", "plugins", "installed_plugins.json");
        var plugins = new Dictionary<string, object>
        {
            ["example@market"] = new[]
            {
                new { scope = "user", installPath = Path.Combine(Root, "installed-plugin") },
                new { scope = "project", installPath = Path.Combine(Root, "project-plugin") }
            }
        };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            plugins
        }));
    }

    internal void RegisterJunieExtension()
    {
        var path = Path.Combine(Root, ".junie", "extensions", "extensions.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """{"market":{"extensions":["installed"]}}""");
    }

    internal async Task<TableView> OpenAsync(Key key, PanelView panel)
    {
        await AgentSessionFixture.ChooseAsync(context, key, "Agentic Skills");
        await context.SettleAsync();
        return AgentSessionFixture.Table(panel);
    }

    internal static string Names(TableView table) => string.Join(", ", table.Items.Cast<AgentSkill>().Select(skill => skill.Name));
    internal static Button SortHeader(TableView table, string column) => table.Columns.Select(item => item.Header)
        .OfType<Button>().Single(button => button.Name == "SkillsSort" + column);

    internal async Task<Control> OpenFilterAsync()
    {
        await context.KeyAsync(Key.F7, RawInputModifiers.Alt);
        return context.Window.ActiveSkillFilter ?? throw new InvalidOperationException("Alt+F7 did not open the skill filter.");
    }

    internal Task ChooseAgentAsync(Control filter, string agent) => ClickCheckAsync(filter, "skill-agent." + agent);
    internal Task ChooseSourceAsync(Control filter, string source) => ClickCheckAsync(filter, "skill-source." + source);
    internal Task CloseFilterAsync(Control filter) => context.ClickAsync(Control<Button>(filter, "CloseSkillFilter"));
    internal Task ClearFilterAsync(Control filter) => context.ClickAsync(Control<Button>(filter, "ClearSkillFilter"));

    internal async Task ChooseSourceWithKeyboardAsync(Control filter, string source)
    {
        var checkbox = Check(filter, "skill-source." + source);
        var node = checkbox.GetVisualAncestors().OfType<TreeViewItem>().First();
        ProbeContext.Check(node.Focus(), "A source node accepts keyboard focus");
        await context.KeyAsync(Key.Space);
    }

    private Task ClickCheckAsync(Control filter, string id) => context.ClickAsync(Check(filter, id));

    private static CheckBox Check(Control filter, string id) => filter.GetVisualDescendants().OfType<CheckBox>()
        .Single(control => AutomationProperties.GetAutomationId(control) == id);

    internal static T Control<T>(Control parent, string name) where T : Control =>
        parent.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
}
