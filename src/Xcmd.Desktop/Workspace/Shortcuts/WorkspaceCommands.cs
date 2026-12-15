// @implements register-shortcuts
using Avalonia.Controls;
using Avalonia.Input;

namespace Xcmd.Desktop.Workspace.Shortcuts;

internal enum HistoryKey
{
    Allow, ReadOnly, Copy, Sort
}
internal enum KeyScope
{
    Panel, PanelWithModifiers, Help, PanelSwitch, Source, Favorites, History, Find, Directory, QuickView, QuickViewFocus, Git, CommandFocus
}
internal sealed record MenuPlace(string Group, int Order, string Title, bool History = false, bool Sessions = false,
    HistoryKey KeyPolicy = HistoryKey.Allow, Action<MenuItem>? Configure = null);

internal sealed class ShortcutOptions
{
    internal MenuPlace? Menu
    {
        get; init;
    }
    internal KeyScope Scope { get; init; } = KeyScope.Panel;
    internal bool Once
    {
        get; init;
    }
    internal Func<bool>? When
    {
        get; init;
    }
}

internal sealed class WorkspaceCommands
{
    internal sealed record Command(Shortcut? Shortcut, Action Execute, MenuPlace? Menu, KeyScope Scope,
        bool Once, Func<bool>? When);

    private readonly List<Command> commands = [];
    internal List<ShortcutHelp> Help { get; } = [];

    public void Bind(Shortcut shortcut, string topic, string description, Action execute, ShortcutOptions? options = null)
    {
        Help.Add(new(topic, shortcut.Keys, description));
        var binding = options ?? new ShortcutOptions();
        commands.Add(new(shortcut, execute, binding.Menu, binding.Scope, binding.Once, binding.When));
    }

    public void MenuOnly(MenuPlace menu, Action execute, Action<MenuItem>? configure = null) =>
        commands.Add(new(null, execute, menu with
        {
            Configure = configure
        }, default, false, null));

    public IEnumerable<Command> Menu(string group) => commands.Where(c => c.Menu?.Group == group).OrderBy(c => c.Menu!.Order);

    public HistoryKey HistoryPolicy(KeyEventArgs e) =>
        commands.FirstOrDefault(c => c.Menu is { KeyPolicy: not HistoryKey.Allow } && c.Shortcut!.Matches(e, c.Scope == KeyScope.PanelWithModifiers))?.Menu?.KeyPolicy ?? HistoryKey.Allow;

    public bool Route(KeyScope scope, KeyEventArgs e, Func<Key, bool> begin)
    {
        foreach (var command in commands)
        {
            if (command.Scope != scope || command.Shortcut?.Matches(e, scope == KeyScope.PanelWithModifiers) != true || command.When?.Invoke() == false)
                continue;
            if (!command.Once || begin(e.Key))
                command.Execute();
            return true;
        }
        return false;
    }
}
