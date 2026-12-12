// @implements browse-agentic-skills, jump-to-name, open-other-panel
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Xcmd.Core.Skills;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Workspace.SkillSearch;

namespace Xcmd.Desktop.Workspace;

internal sealed partial class PanelSourceController
{
    private readonly Border filterHost = new Border { IsVisible = false }.WithFeedbackId("PanelSource.skillsFilterHost");
    internal Control FilterHost => filterHost;
    internal Control? ActiveSkillFilter => filterHost.Child;
    private PanelView? filterOwner;

    internal void OpenSkillFilter(PanelView panel)
    {
        if (window.HasOpenDialog || !panel.ShowsAgentSkills) return;
        if (filterOwner == panel) { CloseSkillFilter(restoreFocus: true); return; }
        CloseSkillFilter();
        window.HideKeyboardHelp();
        window.StopNameSearch();
        window.Activate(panel);
        filterOwner = panel;
        panel.SkillInventoryChanged += RefreshSkillFilter;
        panel.SkillsClosed += CloseWhenSkillsLeave;
        var other = OtherPanel(panel);
        Grid.SetColumn(filterHost, Grid.GetColumn(other));
        other.CancelRename();
        other.IsVisible = false;
        filterHost.IsVisible = true;
        BuildSkillFilter(panel, focus: true);
    }

    internal void CloseSkillFilter(bool restoreFocus = false)
    {
        if (filterOwner is not { } panel) return;
        filterOwner = null;
        panel.SkillInventoryChanged -= RefreshSkillFilter;
        panel.SkillsClosed -= CloseWhenSkillsLeave;
        filterHost.Child = null;
        filterHost.IsVisible = false;
        OtherPanel(panel).IsVisible = true;
        if (restoreFocus) panel.FocusCurrent();
    }

    private void CloseWhenSkillsLeave() => CloseSkillFilter();

    private PanelView OtherPanel(PanelView panel) => panel == window.Left ? window.Right : window.Left;

    private void RefreshSkillFilter()
    {
        if (filterOwner is { } panel) BuildSkillFilter(panel, filterHost.IsKeyboardFocusWithin);
    }

    private void BuildSkillFilter(PanelView panel, bool focus)
    {
        var filter = new SkillFilterPane(panel.CurrentSkillFilter, panel.SkillInventory).WithFeedbackId("PanelSource.skillsFilterDialog");
        filter.Changed += value => panel.ApplySkillFilter(value);
        filter.CloseRequested += () => CloseSkillFilter(restoreFocus: true);
        filterHost.Child = filter;
        if (focus) filter.FocusName();
    }

    internal bool FocusSkillFilter()
    {
        if (filterHost.Child is not SkillFilterPane filter) return false;
        filter.FocusName();
        return true;
    }

    internal bool RouteSkillFilterKey(KeyEventArgs e)
    {
        if (filterOwner is not { } panel || filterHost.Child is not SkillFilterPane { IsKeyboardFocusWithin: true } filter) return false;
        if (PanelShortcuts.EscapeKey.Matches(e)) EscapeSkills(panel, e);
        else if (PanelShortcuts.FindKey.Matches(e))
        {
            if (window.BeginLaunchKey(e.Key)) CloseSkillFilter(restoreFocus: true);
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
        window.Execute(() => panel.ShowAgentSkillsAsync(agentSkills));
        window.Activate(panel);
        panel.FocusCurrent();
    }

    private bool RouteSkillsKey(PanelView panel, KeyEventArgs e)
    {
        if (RouteLocationKey(e)) return true;
        if (PanelShortcuts.EscapeKey.Matches(e)) { EscapeSkills(panel, e); return true; }
        if (window.HandleNameSearchKey(e)) return true;

        if (PanelShortcuts.FindKey.Matches(e))
        {
            if (window.BeginLaunchKey(e.Key)) OpenSkillFilter(panel);
        }
        else if (PanelShortcuts.LocateLeft.Matches(e)) LocateSkill(panel, window.Left);
        else if (PanelShortcuts.LocateRight.Matches(e)) LocateSkill(panel, window.Right);
        else if (PanelShortcuts.RefreshKey.Matches(e)) ShowSkills(panel);
        else if (PanelShortcuts.ViewKey.Matches(e) || CommanderWindow.OpenKey.Matches(e))
        {
            if (window.BeginLaunchKey(e.Key)) window.ViewCurrent();
        }
        else
        {
            e.Handled = panel.HandleCursorKey(e);
            return true;
        }
        e.Handled = true;
        return true;
    }

    private void EscapeSkills(PanelView panel, KeyEventArgs e)
    {
        e.Handled = true;
        if (!window.BeginLaunchKey(e.Key)) return;
        var hadSearch = window.IsNameSearchActive;
        window.StopNameSearch();
        if (panel.CurrentSkillFilter.IsActive)
        {
            if (filterHost.Child is SkillFilterPane filter && filterOwner == panel)
            {
                var restoreListFocus = !filter.IsKeyboardFocusWithin;
                filter.Clear();
                if (restoreListFocus) panel.FocusCurrent();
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
            window.Activate(panel);
            panel.FocusCurrent();
        }
    }

    private void LocateSkill(PanelView panel, PanelView target)
    {
        if (target == panel || panel.SelectedSkillPath is not { } path) return;
        window.Execute(async () =>
        {
            if (!await target.LoadAsync(Path.GetDirectoryName(path)!, selectName: Path.GetFileName(path)))
            {
                window.SetError(target.Session.Error);
                return;
            }
            if (filterOwner == panel) CloseSkillFilter();
            var restoreFocus = target.IsKeyboardFocusWithin;
            target.LeaveSpecialSource();
            if (window.ActivePanel == target)
            {
                window.Activate(target);
                if (restoreFocus) target.FocusCurrent();
            }
            if (!string.Equals(target.Current?.Entry.FullPath, path, StringComparison.OrdinalIgnoreCase))
                window.SetError("The skill file is missing from its folder.");
            target.Table.ScrollIntoView(target.Table.SelectedIndex);
        });
    }
}
