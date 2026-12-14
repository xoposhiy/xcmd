// @implements browse-agentic-skills, jump-to-name

using Xcmd.Core.Browsing;
using Xcmd.Core.Skills;
using Xcmd.Desktop.Features.Panels.Sources;
using Xcmd.Desktop.Features.Panels.Table;

namespace Xcmd.Desktop.Features.Panels;

public sealed partial class PanelView
{
    private AgentSkillsView? skills;
    internal bool ShowsAgentSkills => skills?.IsVisible == true;
    internal string? SelectedSkillPath => ShowsAgentSkills ? skills!.SelectedPath : null;
    internal event Action<PanelView>? SkillsFilterRequested;
    internal event Action? SkillInventoryChanged;
    internal event Action? SkillsClosed;
    internal SkillFilter CurrentSkillFilter => skills!.Filter;
    internal IReadOnlyList<AgentSkill> SkillInventory => skills!.Inventory;
    internal void ApplySkillFilter(SkillFilter filter) => skills!.ApplyFilter(filter);

    private IEnumerable<FileRow> SearchableFiles => Rows.Where(row => !row.Entry.IsParent);
    internal IEnumerable<string> SearchableNames => ShowsAgentSkills
        ? skills!.Rows.Select(skill => skill.Name) : SearchableFiles.Select(row => row.Name);

    internal void SelectNameMatch(string name)
    {
        if (ShowsAgentSkills)
            skills!.Select(skills.Rows.First(skill => skill.Name == name));
        else
            SelectRow(SearchableFiles.First(row => row.Name == name));
    }

    internal bool MoveNameMatch(NameJump search, bool down)
    {
        if (ShowsAgentSkills)
        {
            if (search.Move(skills!.Selected, down, skills.Rows, skill => skill.Name) is not { } skill)
                return false;
            skills.Select(skill);
        }
        else
        {
            if (search.Move(Current, down, SearchableFiles, row => row.Name) is not { } row)
                return false;
            SelectRow(row);
        }
        return true;
    }

    internal Task ShowAgentSkillsAsync(IAgentSkills source)
    {
        if (!ShowsAgentSkills)
        {
            PrepareSpecialSource();
            if (skills == null)
            {
                skills = new AgentSkillsView().WithFeedbackId("PanelView.agentSkills");
                skills.Table.RowOpened += () => OpenRequested?.Invoke(this);
                skills.FilterRequested += () => SkillsFilterRequested?.Invoke(this);
                skills.InventoryChanged += () => SkillInventoryChanged?.Invoke();
                skills.GotFocus += (_, _) => Activate();
                skills.PointerPressed += (_, _) => Activate();
                views.Children.Add(skills);
            }
            files.IsVisible = false;
            skills.IsVisible = true;
            FocusCurrent();
        }
        return skills!.LoadAsync(source);
    }
}
