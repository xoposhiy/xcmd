// @implements jump-to-name, recent-locations, browse-agentic-skills
using Xcmd.Desktop.Workspace.Sources;

namespace Xcmd.Desktop.Workspace;

public sealed partial class CommanderWindow
{
    private static readonly ShortcutHelp NameSearchHelp = new(ShortcutCategory.Panels, "Alt, then type", "Find a name in the panel. Use ↑ or ↓ to visit other matches");

    private readonly PanelNameSearch nameSearch;
    public bool IsNameSearchActive => nameSearch.Active;
    public string NameSearchPrefix => nameSearch.Prefix;
    private void ResetQuickJump() => nameSearch.Reset();
}
