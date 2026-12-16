// @implements jump-to-name, recent-locations, browse-agentic-skills
using Avalonia.Input;
using Xcmd.Core.Browsing;
using Xcmd.Desktop.Features.Panels;
using Xcmd.Infrastructure.Commands;

namespace Xcmd.Desktop.Workspace.Sources;

internal sealed class PanelNameSearch(IPanelSourcePanels panels, Action<string> setStatus,
    Func<string?> lastError, Action<PanelView> rememberDirectory) : IPanelNameSearch
{
    internal bool HandleKey(KeyEventArgs e)
    {
        if (e.Key is Key.LeftAlt or Key.RightAlt)
        {
            Reset();
            nameJump.Begin();
            setStatus("Name search · type part of a name · Esc exits");
            e.Handled = true;
            return true;
        }
        if (nameJump.Active && e.KeyModifiers == KeyModifiers.None && e.Key is Key.Up or Key.Down)
        {
            if (panels.Active.MoveNameMatch(nameJump, e.Key == Key.Down))
                rememberDirectory(panels.Active);
            e.Handled = true;
            return true;
        }
        suppressQuickText = false;
        if (CanJump(e.KeyModifiers) && JumpPhysical(e))
        {
            e.Handled = true;
            return true;
        }
        if (e.Key is not (Key.LeftShift or Key.RightShift))
            Reset();
        return false;
    }

    private readonly List<KeyboardLayouts.Stroke> quickStrokes = [];
    private readonly NameJump nameJump = new();
    internal bool Active => nameJump.Active;
    internal string Prefix => nameJump.Prefix;
    private bool physicalPrefix = true;
    private bool suppressQuickText;

    internal void Reset()
    {
        var active = nameJump.Active;
        nameJump.Reset();
        quickStrokes.Clear();
        physicalPrefix = true;
        suppressQuickText = false;
        if (active)
        {
            panels.Left.ShowNameMatches(null);
            panels.Right.ShowNameMatches(null);
        }
        if (active)
            setStatus(lastError() ?? "Ready");
    }

    private bool CanJump(KeyModifiers modifiers) =>
        (nameJump.Active || modifiers.HasFlag(KeyModifiers.Alt)) && !modifiers.HasFlag(KeyModifiers.Control);

    private bool JumpPhysical(KeyEventArgs e)
    {
        var stroke = KeyboardLayouts.FromPhysicalSymbol(e.PhysicalKey.ToQwertyKeySymbol(false), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        if (stroke == null)
            return false;
        if (!nameJump.Active)
            nameJump.Begin();
        var text = string.IsNullOrEmpty(e.KeySymbol) ? stroke.Fallback : e.KeySymbol;
        var preview = nameJump.Prefix + text;
        var strokes = quickStrokes.Append(stroke).ToArray();
        suppressQuickText = true;
        if (ApplyQuickJump(text, physicalPrefix ? new[] { preview }.Concat(KeyboardLayouts.PhysicalPrefixes(strokes)) : KeyboardLayouts.PrefixCandidates(preview)))
            quickStrokes.Add(stroke);
        return true;
    }

    private bool ApplyQuickJump(string text, IEnumerable<string> prefixes)
    {
        var match = nameJump.Append(text, prefixes, panels.Active.SearchableNames);
        if (match != null)
        {
            panels.Active.ShowNameMatches(nameJump);
            panels.Active.SelectNameMatch(match);
            rememberDirectory(panels.Active);
        }
        setStatus(nameJump.Prefix.Length == 0 ? "Name search · type part of a name · Esc exits" : "Jump to: " + nameJump.Prefix + " · ↑/↓ matches · Esc exits");
        return match != null;
    }

    internal void ReleaseAlt() => suppressQuickText = false;

    internal void JumpText(string text)
    {
        if (suppressQuickText)
        {
            suppressQuickText = false;
            return;
        }
        foreach (var character in text.EnumerateRunes())
        {
            var suffix = character.ToString();
            if (ApplyQuickJump(suffix, KeyboardLayouts.PrefixCandidates(nameJump.Prefix + suffix)))
                physicalPrefix = false;
        }
    }

    bool IPanelNameSearch.Active => Active;
    bool IPanelNameSearch.HandleKey(KeyEventArgs e) => HandleKey(e);
    void IPanelNameSearch.Reset() => Reset();
}
