// @implements browse-agentic-skills, report-control
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Xcmd.Core.Skills;

namespace Xcmd.Desktop.Workspace.SkillSearch;

internal sealed class SkillSourceTree
{
    private readonly SourceBranch[] branches;
    internal TreeView Control { get; } = new TreeView().WithFeedbackId("SkillSourceTree.tree");
    internal event Action? Changed;
    internal SkillSourceChoice[] Selection => branches.SelectMany(branch => branch.Selection).ToArray();

    internal SkillSourceTree(IReadOnlyCollection<SkillLocation> locations, IReadOnlyList<SkillSourceChoice> selected)
    {
        AutomationProperties.SetName(Control, "Installation sources");
        Control.AddHandler(InputElement.KeyDownEvent, ToggleFocusedSource, RoutingStrategies.Tunnel);
        branches = Enum.GetValues<SkillSourceKind>().Select(kind =>
        {
            var agents = locations.Where(location => location.Kind == kind).Select(location => location.Agent)
                .Concat(selected.Where(choice => choice.Kind == kind).Select(choice => choice.Agent).OfType<string>());
            return new SourceBranch(kind, SkillLocation.OrderAgents(agents), selected);
        }).ToArray();
        foreach (var branch in branches)
        {
            Control.Items.Add(branch.Item);
            branch.Changed += () => Changed?.Invoke();
        }
    }

    internal void Clear()
    {
        foreach (var branch in branches)
            branch.SetGroup(false);
    }

    private static void ToggleFocusedSource(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || e.KeyModifiers != KeyModifiers.None ||
            e.Source is not TreeViewItem { Header: CheckBox check })
            return;
        check.IsChecked = check.IsChecked != true;
        check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        e.Handled = true;
    }

    private sealed class SourceBranch
    {
        private readonly SkillSourceKind kind;
        private readonly CheckBox group;
        private readonly (string Agent, CheckBox Check)[] children;
        private bool entireGroup;
        internal TreeViewItem Item
        {
            get;
        }
        internal event Action? Changed;
        internal IEnumerable<SkillSourceChoice> Selection => entireGroup ? [new(kind)]
            : children.Where(child => child.Check.IsChecked == true).Select(child => new SkillSourceChoice(kind, child.Agent));

        internal SourceBranch(SkillSourceKind kind, IEnumerable<string> agents, IReadOnlyList<SkillSourceChoice> selected)
        {
            this.kind = kind;
            entireGroup = selected.Any(choice => choice.Kind == kind && choice.Agent == null);
            group = new CheckBox { Content = Label(kind), FontWeight = FontWeight.SemiBold }.WithFeedbackId("SkillSourceTree.group");
            AutomationProperties.SetAutomationId(group, $"skill-source.{kind}");
            Item = new TreeViewItem { Header = group, IsExpanded = true }.WithFeedbackId("SkillSourceTree.branch");
            children = agents.Select(agent =>
            {
                var check = new CheckBox
                {
                    Content = agent,
                    IsChecked = entireGroup || selected.Contains(new SkillSourceChoice(kind, agent))
                }.WithFeedbackId("SkillSourceTree.agent");
                AutomationProperties.SetAutomationId(check, $"skill-source.{kind}.{agent}");
                Item.Items.Add(new TreeViewItem { Header = check }.WithFeedbackId("SkillSourceTree.leaf"));
                check.Click += (_, _) => { entireGroup = false; UpdateGroup(); };
                return (agent, check);
            }).ToArray();
            group.Click += (_, _) => SetGroup(!entireGroup);
            UpdateGroup();
        }

        internal void SetGroup(bool selected)
        {
            entireGroup = selected;
            foreach (var child in children)
                child.Check.IsChecked = selected;
            UpdateGroup();
        }

        private void UpdateGroup()
        {
            group.IsChecked = entireGroup ? true : children.Any(child => child.Check.IsChecked == true) ? null : false;
            Changed?.Invoke();
        }

        private static string Label(SkillSourceKind kind) => kind switch
        {
            SkillSourceKind.BuiltIn => "Built-in",
            SkillSourceKind.Plugin => "Plugins",
            _ => "Personal folders"
        };
    }
}
