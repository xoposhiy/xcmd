// @implements navigate-panels, favorite-locations
using Avalonia.Input;
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Desktop.Features.Panels.Table;
using Xcmd.Desktop.Workspace.Shortcuts;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    // Enter can move focus to the file panel before the key is released.
    private readonly HashSet<Key> launchKeysHeld = [];
    private bool favoritesKeyHeld;
    private bool HasGitActionsFocus => Left.Git.HasActionFocus || Right.Git.HasActionFocus;

    internal void SwitchPanel()
    {
        ResetQuickJump();
        CommandLine.Completions.Close();
        if (panelSources.FocusSkillFilter())
            return;
        Activate(OppositePanel);
        ActivePanel.FocusCurrent();
    }

    internal bool HandleFavoritesShortcut(KeyEventArgs e)
    {
        if (!Route(KeyScope.Favorites, e))
            return false;
        // The dialog can receive the release after it takes focus.
        favoritesKeyHeld = false;
        return true;
    }

    private bool ReleaseFavoritesKey(KeyEventArgs e)
    {
        if (!LocationShortcuts.Favorites.IsKey(e))
            return false;
        var sawPress = favoritesKeyHeld;
        favoritesKeyHeld = false;
        // Windows can deliver just the release if another shortcut consumes the press.
        return !sawPress && !restarting && !Feedback.IsActive && !IsMenuOpen && !HasOpenDialog
            && !viewing.IsQuickViewFocused && !keyboardHelp.IsKeyboardFocusWithin && HandleFavoritesShortcut(e);
    }
}
