// @implements browse-agentic-skills, sort-entries
using Avalonia.Controls;
using Xcmd.Core.Browsing;
using Xcmd.Core.Skills;
using Xcmd.Desktop.Features.Panels.Table;

namespace Xcmd.Desktop.Features.Panels.Sources;

internal sealed partial class AgentSkillsView
{
    private static readonly IComparer<string> NameOrder = Comparer<string>.Create(PanelRules.NaturalCompare);
    private readonly Dictionary<SkillSortColumn, (string Title, Button Header)> headers = [];
    private SkillCatalog catalog = new([], 0);
    private SkillSortColumn sortColumn;
    private bool descending;

    internal SkillFilter Filter { get; private set; } = new();
    internal IReadOnlyList<AgentSkill> Inventory => catalog.Skills;

    internal void ApplyFilter(SkillFilter filter)
    {
        Filter = filter;
        UpdateShortcuts();
        PublishRows(false);
    }

    private void SortBy(SkillSortColumn column)
    {
        descending = sortColumn == column && !descending;
        sortColumn = column;
        foreach (var (field, (title, header)) in headers)
            header.Content = PanelTable.SortCaption(title, sortColumn == field, descending);
        PublishRows(true);
    }

    private void PublishRows(bool focus)
    {
        var selectedPath = Selected?.FilePath;
        var matching = catalog.Skills.Where(Filter.Matches);
        var ordered = descending ? matching.OrderByDescending(SortKey, NameOrder) : matching.OrderBy(SortKey, NameOrder);
        var rows = ordered.ThenBy(skill => skill.Name, NameOrder).ThenBy(skill => skill.FilePath, StringComparer.OrdinalIgnoreCase).ToArray();
        Table.ItemsSource = rows;
        Table.SelectedItem = rows.FirstOrDefault(skill => skill.Locations.Any(location =>
            string.Equals(location.FilePath, selectedPath, StringComparison.OrdinalIgnoreCase))) ?? rows.FirstOrDefault();
        if (focus)
            Table.FocusRow(Table.SelectedIndex);
        status.Text = ListStatus(rows.Length);
        if (catalog.UnreadableLocations > 0)
            status.Text += $" · Unreadable locations: {catalog.UnreadableLocations}";
    }

    private string SortKey(AgentSkill skill) => sortColumn switch
    {
        SkillSortColumn.Agents => skill.AgentsText,
        SkillSortColumn.Source => skill.SourceText,
        _ => skill.Name
    };

    private string ListStatus(int shown)
    {
        if (Filter.IsActive)
            return shown == 0 ? "No skills match the filters" : $"Skills: {shown} of {catalog.Skills.Count} · Filtered";
        return shown == 0 ? "No installed skills found" : $"Skills: {shown}";
    }
}
