// @implements browse-agentic-skills, jump-to-name, open-other-panel
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Xcmd.Core.Skills;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Workspace.SkillSearch;

namespace Xcmd.Desktop.Workspace.Sources;

internal sealed partial class PanelSourceController
{
    private readonly Border filterHost = new Border { IsVisible = false }.WithFeedbackId("PanelSource.skillsFilterHost");
    internal Control FilterHost => filterHost;
    internal Control? ActiveSkillFilter => filterHost.Child;
    private PanelView? filterOwner;

    internal void OpenSkillFilter(PanelView panel)
    {
        if (host.HasOpenDialog() || !panel.ShowsAgentSkills)
            return;
        if (filterOwner == panel)
        {
            CloseSkillFilter(restoreFocus: true);
            return;
        }
        CloseSkillFilter();
        actions.HideKeyboardHelp();
        host.NameSearch.Reset();
        host.Panels.Activate(panel);
        filterOwner = panel;
        panel.SkillInventoryChanged += RefreshSkillFilter;
        panel.SkillsClosed += CloseWhenSkillsLeave;
        var other = host.Panels.Other(panel);
        Grid.SetColumn(filterHost, Grid.GetColumn(other));
        other.CancelRename();
        other.IsVisible = false;
        filterHost.IsVisible = true;
        BuildSkillFilter(panel, focus: true);
    }

    internal void CloseSkillFilter(bool restoreFocus = false)
    {
        if (filterOwner is not { } panel)
            return;
        filterOwner = null;
        panel.SkillInventoryChanged -= RefreshSkillFilter;
        panel.SkillsClosed -= CloseWhenSkillsLeave;
        filterHost.Child = null;
        filterHost.IsVisible = false;
        host.Panels.Other(panel).IsVisible = true;
        if (restoreFocus)
            panel.FocusCurrent();
    }

    private void CloseWhenSkillsLeave() => CloseSkillFilter();

    private void RefreshSkillFilter()
    {
        if (filterOwner is { } panel)
            BuildSkillFilter(panel, filterHost.IsKeyboardFocusWithin);
    }

    private void BuildSkillFilter(PanelView panel, bool focus)
    {
        var filter = new SkillFilterPane(panel.CurrentSkillFilter, panel.SkillInventory).WithFeedbackId("PanelSource.skillsFilterDialog");
        filter.Changed += value => panel.ApplySkillFilter(value);
        filter.CloseRequested += () => CloseSkillFilter(restoreFocus: true);
        filterHost.Child = filter;
        if (focus)
            filter.FocusName();
    }

    internal bool FocusSkillFilter()
    {
        if (filterHost.Child is not SkillFilterPane filter)
            return false;
        filter.FocusName();
        return true;
    }

    internal bool RouteSkillFilterKey(KeyEventArgs e)
    {
        if (filterOwner is not { } panel || filterHost.Child is not SkillFilterPane { IsKeyboardFocusWithin: true } filter)
            return false;
        if (PanelShortcuts.EscapeKey.Matches(e))
            EscapeSkills(panel, e);
        else if (PanelShortcuts.FindKey.Matches(e))
        {
            if (actions.BeginLaunchKey(e.Key))
                CloseSkillFilter(restoreFocus: true);
            e.Handled = true;
        }
        else if (PanelShortcuts.ViewKey.Matches(e) || PanelShortcuts.RefreshKey.Matches(e))
            return RouteSkillsKey(panel, e);
        else if (filter.NameFocused && e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Shift)
        {
            panel.FocusCurrent();
            e.Handled = true;
        }
        return true;
    }

    internal bool IsFilterControl(Control control) => filterHost.IsVisualAncestorOf(control);

    private void ShowSkills(PanelView panel)
    {
        host.Ui.Execute(() => panel.ShowAgentSkillsAsync(agentSkills));
        host.Panels.Activate(panel);
        panel.FocusCurrent();
    }

    private bool RouteSkillsKey(PanelView panel, KeyEventArgs e)
    {
        if (actions.RouteLocationKey(e))
            return true;
        if (PanelShortcuts.EscapeKey.Matches(e))
        {
            EscapeSkills(panel, e);
            return true;
        }
        if (host.NameSearch.HandleKey(e))
            return true;

        RouteSkillCommand(panel, e);
        return true;
    }

    private void RouteSkillCommand(PanelView panel, KeyEventArgs e)
    {
        if (PanelShortcuts.FindKey.Matches(e))
        {
            if (actions.BeginLaunchKey(e.Key))
                OpenSkillFilter(panel);
        }
        else if (PanelShortcuts.LocateLeft.Matches(e))
            LocateSkill(panel, host.Panels.Left);
        else if (PanelShortcuts.LocateRight.Matches(e))
            LocateSkill(panel, host.Panels.Right);
        else if (PanelShortcuts.RefreshKey.Matches(e))
            ShowSkills(panel);
        else if (PanelShortcuts.ViewKey.Matches(e) || PanelShortcuts.OpenKey.Matches(e))
        {
            if (actions.BeginLaunchKey(e.Key))
                actions.ViewCurrent();
        }
        else
        {
            e.Handled = panel.HandleCursorKey(e);
            return;
        }
        e.Handled = true;
    }

    private void EscapeSkills(PanelView panel, KeyEventArgs e)
    {
        e.Handled = true;
        if (!actions.BeginLaunchKey(e.Key))
            return;
        var hadSearch = host.NameSearch.Active;
        host.NameSearch.Reset();
        if (panel.CurrentSkillFilter.IsActive)
        {
            if (filterHost.Child is SkillFilterPane filter && filterOwner == panel)
            {
                var restoreListFocus = !filter.IsKeyboardFocusWithin;
                filter.Clear();
                if (restoreListFocus)
                    panel.FocusCurrent();
            }
            else
            {
                panel.ApplySkillFilter(new SkillFilter());
                panel.FocusCurrent();
            }
        }
        else if (!hadSearch)
        {
            panel.LeaveSpecialSource();
            host.Panels.Activate(panel);
            panel.FocusCurrent();
        }
    }

    private void LocateSkill(PanelView panel, PanelView target)
    {
        if (target == panel || panel.SelectedSkillPath is not { } path)
            return;
        host.Ui.Execute(async () =>
        {
            if (!await target.LoadAsync(Path.GetDirectoryName(path)!, selectName: Path.GetFileName(path)))
            {
                host.Ui.SetError(target.Session.Error);
                return;
            }
            if (filterOwner == panel)
                CloseSkillFilter();
            var restoreFocus = target.IsKeyboardFocusWithin;
            target.LeaveSpecialSource();
            if (host.Panels.Active == target)
            {
                host.Panels.Activate(target);
                if (restoreFocus)
                    target.FocusCurrent();
            }
            if (!string.Equals(target.Current?.Entry.FullPath, path, StringComparison.OrdinalIgnoreCase))
                host.Ui.SetError("The skill file is missing from its folder.");
            target.Table.ScrollIntoView(target.Table.SelectedIndex);
        });
    }
}
