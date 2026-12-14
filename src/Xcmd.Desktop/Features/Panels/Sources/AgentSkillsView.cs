// @implements browse-agentic-skills, jump-to-name, sort-entries, shared-controls, report-control
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Xcmd.Core.Browsing;
using Xcmd.Core.Skills;
using Xcmd.Desktop.Features.Panels.Table;

namespace Xcmd.Desktop.Features.Panels.Sources;

internal sealed partial class AgentSkillsView : Grid
{
    internal TextBlock Heading
    {
        get;
    } = new TextBlock
    {
        Text = "Agentic Skills",
        Margin = UiPalette.CellPadding,
        FontWeight = FontWeight.SemiBold,
        VerticalAlignment = VerticalAlignment.Center
    }.WithFeedbackId("AgentSkillsView.heading");

    internal PanelTable Table { get; } = new PanelTable().WithFeedbackId("AgentSkillsView.table");
    internal AgentSkill? Selected => Table.SelectedItem as AgentSkill;
    internal string? SelectedPath => Selected is { } skill ? Filter.FilePathFor(skill) : null;
    internal IEnumerable<AgentSkill> Rows => Table.Items.Cast<AgentSkill>();
    internal event Action? FilterRequested;
    internal event Action? InventoryChanged;
    private NameJump? nameSearch;
    private readonly TextBlock status = new TextBlock
    {
        Margin = UiPalette.CellPadding,
        Foreground = UiPalette.Secondary,
        FontSize = UiPalette.MetaSize
    }.WithFeedbackId("AgentSkillsView.status");
    private readonly TextBlock shortcuts = new TextBlock
    {
        Margin = UiPalette.CellPadding,
        Foreground = UiPalette.Secondary,
        FontSize = UiPalette.MetaSize,
        TextWrapping = TextWrapping.Wrap
    }.WithFeedbackId("AgentSkillsView.shortcuts");
    private CancellationTokenSource? loading;

    internal AgentSkillsView()
    {
        Background = UiPalette.AgentSessions;
        Table.Background = Background;
        AutomationProperties.SetName(Table, "Installed agent skills");
        RowDefinitions = new RowDefinitions("34,*,Auto");
        AddColumn(SkillSortColumn.Name, "Skill", 1, NameCell);
        AddColumn(SkillSortColumn.Agents, "Agents", 1.2, AgentCell);
        AddColumn(SkillSortColumn.Source, "Source", 1.2, SourceCell);
        Children.Add(BuildHeading());
        SetRow(Table, 1);
        Children.Add(Table);
        var footer = new StackPanel { Margin = new Thickness(0, 4), Spacing = 2 }.WithFeedbackId("AgentSkillsView.footer");
        footer.Children.Add(status);
        UpdateShortcuts();
        footer.Children.Add(shortcuts);
        SetRow(footer, 2);
        Children.Add(footer);
    }

    internal async Task LoadAsync(IAgentSkills source)
    {
        Cancel();
        using var request = new CancellationTokenSource();
        loading = request;
        status.Text = "Finding installed skills…";
        try
        {
            var result = await source.ReadAsync(request.Token);
            if (request.IsCancellationRequested)
                return;
            catalog = result;
            PublishRows(Table.IsKeyboardFocusWithin);
            InventoryChanged?.Invoke();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally { if (loading == request) loading = null; }
    }

    internal void Cancel() => loading?.Cancel();

    private void UpdateShortcuts() => shortcuts.Text = "Alt+letter Find  ·  F3 View  ·  Ctrl+←/→ Locate  ·  Ctrl+R Refresh  ·  " +
        (Filter.IsActive ? "Esc\u00a0Clear\u00a0filter" : "Esc\u00a0Return");

    internal void Select(AgentSkill skill)
    {
        Table.SelectedItem = skill;
        Table.FocusRow(Table.SelectedIndex);
    }

    internal void ShowNameMatches(NameJump? search)
    {
        nameSearch = search;
        foreach (var cell in Table.GetVisualDescendants().OfType<FileNameText>())
            UpdateNameMatch(cell);
    }

    private TextBlock NameCell(AgentSkill skill)
    {
        var cell = new FileNameText
        {
            Text = skill.Name,
            Foreground = UiPalette.Text,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        }.WithFeedbackId("AgentSkillsView.nameCell");
        ToolTip.SetTip(cell, Filter.FilePathFor(skill));
        UpdateNameMatch(cell);
        return cell;
    }

    private void UpdateNameMatch(FileNameText cell)
    {
        var match = nameSearch?.Match(cell.Text!);
        cell.MatchStart = match?.Start ?? 0;
        cell.MatchLength = match?.Length ?? 0;
    }

    private Grid BuildHeading()
    {
        var heading = new Grid { ColumnDefinitions = new("*,Auto") }.WithFeedbackId("AgentSkillsView.headingRow");
        heading.Children.Add(Heading);
        var filter = new Button
        {
            Content = "Filter… (Alt+F7)",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0)
        }.WithFeedbackId("AgentSkillsView.filter");
        filter.Classes.Add("quiet");
        filter.Click += (_, _) => FilterRequested?.Invoke();
        SetColumn(filter, 1);
        heading.Children.Add(filter);
        return heading;
    }

    private void AddColumn(SkillSortColumn column, string title, double weight, Func<AgentSkill, TextBlock> cell)
    {
        var header = PanelTable.SortHeader(PanelTable.SortCaption(title, sortColumn == column, descending));
        header.Name = "SkillsSort" + column;
        header.Click += (_, _) => SortBy(column);
        headers.Add(column, (title, header));
        Table.Columns.Add(new TableViewColumn
        {
            Header = header,
            Width = new GridLength(weight, GridUnitType.Star),
            MinWidth = column == SkillSortColumn.Agents ? 144 : 60,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            CellTemplate = new FuncDataTemplate<AgentSkill>((skill, _) => skill == null ? null : cell(skill))
        });
    }

    private static TextBlock AgentCell(AgentSkill skill) => Cell(skill.AgentsText, skill.AgentsText);

    private static TextBlock SourceCell(AgentSkill skill) => Cell(
        skill.SourceText, string.Join("\n", skill.Locations.Select(location => location.FilePath)));

    private static TextBlock Cell(string value, string tip)
    {
        var text = new TextBlock
        {
            Text = value,
            Foreground = UiPalette.Text,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        }.WithFeedbackId("AgentSkillsView.cell");
        ToolTip.SetTip(text, tip);
        return text;
    }
}
