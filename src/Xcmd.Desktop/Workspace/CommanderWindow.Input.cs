// @implements navigate-panels, register-shortcuts, jump-to-name, view-recent-agent-sessions, browse-agentic-skills
using Avalonia.Input;
using Xcmd.Core.Commands;
using Xcmd.Desktop.Workspace.Shortcuts;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (LocationShortcuts.Favorites.IsKey(e))
            favoritesKeyHeld = true;
        if (HandleRestrictedKeyDown(e) || RouteWorkspaceInput(e))
            return;
        if (HandleInputBeforePanel(e) || HandlePanelInput(e))
            return;
    }

    private bool HandleInputBeforePanel(KeyEventArgs e)
    {
        if (HandleFavoritesShortcut(e))
        {
            e.Handled = true;
            return true;
        }
        if (HandleFocusedWorkspaceInput(e))
            return true;
        if (ActivePanel.EditingRow != null)
        {
            HandleRenameKey(e);
            return true;
        }
        if (HandleQuickViewKey(e))
        {
            e.Handled = true;
            return true;
        }
        if (HandlePanelShortcut(e))
        {
            e.Handled = true;
            return true;
        }
        return false;
    }

    private bool HandlePanelInput(KeyEventArgs e)
    {
        if (nameSearch.HandleKey(e))
            return true;
        if (!HandlePanelKey(e))
            return false;
        Trace.Add($"key: {e.KeyModifiers}+{e.Key}; panel: {ActivePanel.Id}");
        e.Handled = true;
        return true;
    }

    private bool HandleFocusedWorkspaceInput(KeyEventArgs e)
    {
        if (HandleGitActionInput(e))
            return true;
        if (GitHistory.CancelPending(e))
        {
            e.Handled = true;
            return true;
        }
        return HandleFindInput(e) || HandleFocusedInput(e) || HandleGitInput(e);
    }

    private bool HandleRestrictedKeyDown(KeyEventArgs e)
    {
        if (restarting)
        {
            e.Handled = true;
            return true;
        }
        if (!Feedback.IsPicking)
            return false;
        if (e.Key == Key.Escape)
            Feedback.Cancel();
        e.Handled = true;
        return true;
    }

    private bool HandleGitActionInput(KeyEventArgs e)
    {
        if (!HasGitActionsFocus)
            return false;
        if (e.Key == Key.Enter && !BeginLaunchKey(e.Key))
            e.Handled = true;
        return true;
    }

    private bool HandleFindInput(KeyEventArgs e)
    {
        if (!Route(KeyScope.Find, e))
            return false;
        ResetQuickJump();
        e.Handled = true;
        return true;
    }

    private bool HandleGitInput(KeyEventArgs e)
    {
        if (!HandleGitKey(e))
            return false;
        ResetQuickJump();
        e.Handled = true;
        return true;
    }

    private bool RouteWorkspaceInput(KeyEventArgs e) =>
        IsMenuOpen || HasOpenDialog || HandleWorkspaceShortcut(KeyScope.Help, e) || keyboardHelp.RouteKey(e, SwitchPanel) || HandleWorkspaceShortcut(KeyScope.Source, e) ||
        panelSources.RouteSkillFilterKey(e) || panelSources.RouteKey(e) || RouteQuickViewInput(e) || HandleWorkspaceShortcut(KeyScope.PanelSwitch, e);

    internal bool HandleWorkspaceShortcut(KeyScope scope, KeyEventArgs e)
    {
        if (!Route(scope, e))
            return false;
        e.Handled = true;
        return true;
    }

    internal bool BeginLaunchKey(Key key) => launchKeysHeld.Add(key);

    private void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (restarting || Feedback.IsActive || keyboardHelp.IsKeyboardFocusWithin || ActiveSkillFilter?.IsKeyboardFocusWithin == true)
            return;
        if (ActivePanel.EditingRow != null || HasOpenDialog || IsMenuOpen || viewing.IsQuickViewFocused || CommandLine.HasKeyboardFocus || string.IsNullOrEmpty(e.Text))
            return;
        if (ActivePanel.ShowsSpecialSource && (!ActivePanel.ShowsAgentSkills || !nameSearch.Active || !ActivePanel.IsKeyboardFocusWithin))
            return;
        if (!nameSearch.Active)
        {
            CommandLine.InsertText(e.Text);
            e.Handled = true;
            return;
        }
        nameSearch.JumpText(e.Text);
        e.Handled = true;
    }
}
