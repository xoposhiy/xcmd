// @implements register-shortcuts
using Avalonia.Input;

namespace Xcmd.Desktop.Shared.Ui;

internal sealed record ShortcutHelp(string Topic, string Keys, string Description);

internal sealed class Shortcut
{
    private readonly KeyGesture[] gestures;
    private readonly PhysicalKey physical;
    public KeyGesture Gesture => gestures[0];
    public string Keys
    {
        get;
    }

    private readonly string[] symbols;

    public Shortcut(string keys, bool matchPhysical = false, params string[] symbols)
    {
        gestures = keys.Split(" / ").Select(KeyGesture.Parse).ToArray();
        this.symbols = symbols;
        if (matchPhysical)
            physical = Gesture.Key switch
            {
                Key.OemTilde => PhysicalKey.Backquote,
                Key.OemBackslash => PhysicalKey.Backslash,
                _ => Enum.Parse<PhysicalKey>(Gesture.Key.ToString())
            };
        var layoutKeys = symbols.Where(symbol => symbol.Length == 1 && char.IsLower(symbol[0]))
            .Select(symbol => Display(Gesture, symbol));
        Keys = string.Join(" / ", gestures.Select(gesture => Display(gesture)).Concat(layoutKeys));
    }

    public bool IsKey(KeyEventArgs e) => e.Key == Gesture.Key || physical != PhysicalKey.None && e.PhysicalKey == physical;
    public bool Matches(KeyEventArgs e, bool allowExtraModifiers = false)
    {
        foreach (var gesture in gestures)
        {
            var modifiers = allowExtraModifiers ? e.KeyModifiers & gesture.KeyModifiers : e.KeyModifiers;
            if (gesture.KeyModifiers != modifiers)
                continue;
            if (gesture.Key == e.Key)
                return true;
            if (gesture.Key == Gesture.Key && (IsKey(e) || Array.IndexOf(symbols, e.KeySymbol) >= 0))
                return true;
        }
        return false;
    }

    public string AccessLabel(string text)
    {
        var index = text.IndexOf(Gesture.Key.ToString(), StringComparison.OrdinalIgnoreCase);
        return index < 0 ? text : text.Insert(index, "_");
    }

    private static string Display(KeyGesture gesture, string? symbol = null)
    {
        var key = symbol ?? gesture.Key switch
        {
            Key.Left => "←",
            Key.Right => "→",
            Key.Up => "↑",
            Key.Down => "↓",
            Key.PageUp => "PgUp",
            Key.PageDown => "PgDn",
            Key.Escape => "Esc",
            Key.Enter => "Enter",
            Key.Back => "Backspace",
            Key.OemBackslash => @"\",
            Key.OemTilde => "`",
            >= Key.D0 and <= Key.D9 => ((int)(gesture.Key - Key.D0)).ToString(),
            _ => gesture.Key.ToString()
        };
        var text = gesture.ToString();
        var plus = text.LastIndexOf('+');
        return plus < 0 ? key : text[..(plus + 1)] + key;
    }
}

internal class ShortcutGroup(string topic)
{
    private readonly List<ShortcutHelp> entries = [];
    public IReadOnlyList<ShortcutHelp> Entries => entries;

    public Shortcut Define(string keys, string description)
    {
        var shortcut = new Shortcut(keys);
        Describe(shortcut, description);
        return shortcut;
    }

    public void Describe(Shortcut shortcut, string description) => Hint(shortcut.Keys, description);
    public void Hint(string keys, string description) => entries.Add(new(topic, keys, description));
}

internal sealed class ShortcutActions<T>(string topic) : ShortcutGroup(topic)
{
    private readonly List<(Shortcut Key, Action<T> Run, Func<T, bool>? When)> bindings = [];

    public void Bind(string keys, string description, Action<T> run, Func<T, bool>? when = null) =>
        bindings.Add((Define(keys, description), run, when));

    public void Bind(Shortcut key, string description, Action<T> run, Func<T, bool>? when = null)
    {
        Describe(key, description);
        bindings.Add((key, run, when));
    }

    public bool Route(T owner, KeyEventArgs e)
    {
        foreach (var binding in bindings)
        {
            if (!binding.Key.Matches(e) || binding.When?.Invoke(owner) == false)
                continue;
            binding.Run(owner);
            return true;
        }
        return false;
    }
}

internal static class ShortcutCategory
{
    public const string Files = "File actions", Panels = "Panels and folders", Selection = "File selection, sorting and sizes";
    public const string Transfers = "Copy, move and delete", History = "History and favorites", Command = "Command line";
    public const string Search = "Find files and search results", Reader = "File viewer and Quick View", FindText = "Search inside the viewer";
    public const string Json = "Structured JSON", Archives = "Archives", Git = "Git history and changes", Sessions = "Agent sessions";
    public const string Skills = "Agentic Skills";
    public const string Dialogs = "File operation dialogs", Help = "Help and feedback";

    private static readonly string[] order = [Files, Panels, Selection, Transfers, History, Command, Search, Reader, FindText, Json, Archives, Git, Sessions, Skills, Dialogs, Help];
    public static int Position(string topic)
    {
        var index = Array.IndexOf(order, topic);
        return index < 0 ? int.MaxValue : index;
    }
}
