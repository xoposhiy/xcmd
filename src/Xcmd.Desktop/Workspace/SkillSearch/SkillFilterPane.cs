// @implements browse-agentic-skills, report-control
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Xcmd.Core.Skills;

namespace Xcmd.Desktop.Workspace.SkillSearch;

internal sealed class SkillFilterPane : Border
{
    private readonly TextBox name = new TextBox
    {
        Name = "SkillFilterName",
        PlaceholderText = "Any name"
    }.WithFeedbackId("SkillFilterDialog.name");

    private readonly TextBlock preview = new TextBlock
    {
        Foreground = UiPalette.Secondary,
        VerticalAlignment = VerticalAlignment.Center
    }.WithFeedbackId("SkillFilterDialog.preview");

    private readonly SkillSourceTree sources;
    private readonly IReadOnlyList<AgentSkill> inventory;
    private readonly List<CheckBox> agents = [];
    private readonly List<RadioButton> copies = [];
    private SkillLocationFilter copyFilter;
    private bool clearing;
    internal bool NameFocused => name.IsKeyboardFocusWithin;
    internal event Action<SkillFilter>? Changed;
    internal event Action? CloseRequested;

    internal SkillFilterPane(SkillFilter current, IReadOnlyList<AgentSkill> inventory)
    {
        this.inventory = inventory;
        Background = UiPalette.Surface;
        BorderBrush = UiPalette.Divider;
        BorderThickness = new Thickness(1);
        ClipToBounds = true;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        var locations = inventory.SelectMany(skill => skill.Locations).ToArray();
        sources = new SkillSourceTree(locations, current.Sources ?? []);
        copyFilter = current.Copies;
        name.Text = current.Name;
        BuildContent(current, locations);
        ObserveFilterChanges();
        UpdateFilter();
    }

    private void BuildContent(SkillFilter current, SkillLocation[] locations)
    {
        var nameLabel = new TextBlock { Text = "Name contains", FontWeight = FontWeight.SemiBold }.WithFeedbackId("SkillFilterDialog.nameLabel");
        AutomationProperties.SetLabeledBy(name, nameLabel);
        var query = new StackPanel
        {
            Spacing = 6,
            Children = { nameLabel, name }
        }.WithFeedbackId("SkillFilterDialog.query");

        var sections = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 12 }.WithFeedbackId("SkillFilterDialog.sections");
        sections.Children.Add(AgentAndCopyChoices(current, locations));
        var sourceSection = new Grid { RowDefinitions = new("Auto,Auto,*"), RowSpacing = 6 }.WithFeedbackId("SkillFilterDialog.sourceSection");
        sourceSection.Children.Add(SectionTitle("Source types"));
        AddAt(sourceSection, Hint("Choose a whole group or an agent within it."), 1);
        AddAt(sourceSection, sources.Control, 2);
        Grid.SetColumn(sourceSection, 1);
        sections.Children.Add(sourceSection);
        var root = new Grid { RowDefinitions = new("Auto,Auto,*,Auto"), RowSpacing = 10, Margin = UiPalette.FormMargin }
            .WithFeedbackId("SkillFilterDialog.content");
        root.Children.Add(BuildHeading());
        AddAt(root, query, 1);
        AddAt(root, sections, 2);
        AddAt(root, BuildActions(), 3);
        Child = root;
    }

    private void ObserveFilterChanges()
    {
        name.TextChanged += (_, _) => UpdateFilter();
        sources.Changed += UpdateFilter;
        foreach (var agent in agents)
            agent.IsCheckedChanged += (_, _) => UpdateFilter();
    }

    private Grid BuildHeading()
    {
        var header = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12 }.WithFeedbackId("SkillFilterPane.header");
        var title = SectionTitle("Filter agentic skills");
        title.VerticalAlignment = VerticalAlignment.Center;
        var close = new Button { Content = "Close", Name = "CloseSkillFilter" }.WithFeedbackId("SkillFilterPane.close");
        close.Click += (_, _) => CloseRequested?.Invoke();
        Grid.SetColumn(close, 1);
        header.Children.Add(title);
        header.Children.Add(close);
        return header;
    }

    private Grid BuildActions()
    {
        var clear = new Button { Content = "Clear filters", Name = "ClearSkillFilter" }.WithFeedbackId("SkillFilterDialog.clear");
        clear.Click += (_, _) => Clear();
        var footer = new Grid
        {
            ColumnDefinitions = new("*,Auto"),
            ColumnSpacing = 12
        }.WithFeedbackId("SkillFilterDialog.footer");
        Grid.SetColumn(clear, 1);
        footer.Children.Add(preview);
        footer.Children.Add(clear);
        return footer;
    }

    private Control AgentAndCopyChoices(SkillFilter current, IEnumerable<SkillLocation> locations)
    {
        var agentList = CreateAgentChoices(current, locations);
        var copyChoices = CreateCopyChoices(current);
        var stack = new StackPanel
        {
            Spacing = 8,
            Children = { SectionTitle("Agents and shared folders"), Hint("Check any to include. Leave empty to include all."), agentList,
                SectionTitle("Copies"), copyChoices }
        }.WithFeedbackId("SkillFilterDialog.agentSection");
        return new ScrollViewer { Content = stack }.WithFeedbackId("SkillFilterDialog.agentScroll");
    }

    private WrapPanel CreateAgentChoices(SkillFilter current, IEnumerable<SkillLocation> locations)
    {
        var agentList = new WrapPanel().WithFeedbackId("SkillFilterDialog.agents");
        foreach (var agent in SkillLocation.OrderAgents(locations.Select(location => location.Agent).Concat(current.Agents ?? [])))
        {
            var check = new CheckBox { Content = agent, Margin = new Thickness(0, 0, 10, 0), IsChecked = current.Agents?.Contains(agent, StringComparer.OrdinalIgnoreCase) == true }
                .WithFeedbackId("SkillFilterDialog.agent");
            AutomationProperties.SetAutomationId(check, "skill-agent." + agent);
            agents.Add(check);
            agentList.Children.Add(check);
        }
        return agentList;
    }

    private StackPanel CreateCopyChoices(SkillFilter current)
    {
        var copyChoices = new StackPanel { Spacing = 2 }.WithFeedbackId("SkillFilterDialog.copies");
        foreach (var (value, label) in new[] { (SkillLocationFilter.Any, "Any number"),
                     (SkillLocationFilter.Single, "One location"), (SkillLocationFilter.Multiple, "Multiple locations") })
        {
            var radio = new RadioButton
            {
                Content = label,
                GroupName = "SkillCopyCount",
                IsChecked = current.Copies == value,
                Name = "SkillCopies" + value
            }.WithFeedbackId("SkillFilterDialog.copyChoice");
            radio.IsCheckedChanged += (_, _) =>
            {
                if (radio.IsChecked != true)
                    return;
                copyFilter = value;
                UpdateFilter();
            };
            copies.Add(radio);
            copyChoices.Children.Add(radio);
        }
        return copyChoices;
    }

    internal void FocusName()
    {
        name.Focus();
        name.SelectAll();
    }

    internal void Clear()
    {
        clearing = true;
        name.Text = "";
        foreach (var agent in agents)
            agent.IsChecked = false;
        sources.Clear();
        copies[0].IsChecked = true;
        clearing = false;
        UpdateFilter();
    }

    private void UpdateFilter()
    {
        if (clearing)
            return;
        var filter = new SkillFilter(name.Text?.Trim() ?? "",
            agents.Where(agent => agent.IsChecked == true).Select(agent => (string)agent.Content!).ToArray(),
            sources.Selection, copyFilter);
        preview.Text = $"Matches: {inventory.Count(filter.Matches)} of {inventory.Count}";
        Changed?.Invoke(filter);
    }

    private static TextBlock SectionTitle(string text) => new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }
        .WithFeedbackId("SkillFilterDialog.sectionTitle");

    private static TextBlock Hint(string text) => new TextBlock { Text = text, Foreground = UiPalette.Secondary, TextWrapping = TextWrapping.Wrap }
        .WithFeedbackId("SkillFilterDialog.hint");

    private static void AddAt(Grid grid, Control control, int row)
    {
        Grid.SetRow(control, row);
        grid.Children.Add(control);
    }
}
