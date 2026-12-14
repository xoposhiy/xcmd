// @implements choose-view-mode, open-viewers
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Xcmd.Core.StructuredJson;

namespace Xcmd.Desktop.Features.Viewer.Structured;

internal sealed partial class StructuredJsonReader
{
    private readonly Queue<PeerCommand> peerCommands = new();
    private bool processingPeers;
    private sealed record PeerCommand(Func<StructuredJsonFolds, StructuredJsonTree, int, CancellationToken, JsonPeerResult> Run, bool Move);

    internal static readonly Shortcut CopyKey = new("Ctrl+C / Ctrl+Insert"), SelectAllKey = new("Ctrl+A");
    internal static readonly ShortcutActions<StructuredJsonReader> Keys = CreateShortcuts();

    private static ShortcutActions<StructuredJsonReader> CreateShortcuts()
    {
        var keys = new ShortcutActions<StructuredJsonReader>(ShortcutCategory.Json);
        keys.Bind(CopyKey, "Copy the selection", r => r.Copy());
        keys.Bind(SelectAllKey, "Select all", r => r.SelectAll());
        keys.Bind("Space", "Fold or unfold the current item", r => r.ToggleStructured(r.CaptureStructuredCursor().Element));
        keys.Bind("Ctrl+Space", "Apply this fold layout to matching items", r => r.StartStructuredPeerCommand(JsonPeerAction.ApplyLayout));
        keys.Bind("Alt+Up", "Move to the previous sibling", r => r.MoveStructuredElement(Key.Up));
        keys.Bind("Alt+Down", "Move to the next sibling", r => r.MoveStructuredElement(Key.Down));
        keys.Bind("Alt+Left", "Move to the parent", r => r.MoveStructuredElement(Key.Left));
        keys.Bind("Alt+Right", "Move to the first child", r => r.MoveStructuredElement(Key.Right));
        keys.Bind("Ctrl+Alt+Up", "Move to the previous matching item", r => r.MoveStructuredPeer(Key.Up));
        keys.Bind("Ctrl+Alt+Down", "Move to the next matching item", r => r.MoveStructuredPeer(Key.Down));
        keys.Bind("Ctrl+Alt+Left", "Fold matching items", r => r.MoveStructuredPeer(Key.Left));
        keys.Bind("Ctrl+Alt+Right", "Unfold matching items", r => r.MoveStructuredPeer(Key.Right));
        return keys;
    }

    public bool HandleKey(KeyEventArgs e)
    {
        if (!IsActive || !textContent.IsKeyboardFocusWithin || textContent.ContextMenu?.IsOpen == true)
            return false;
        if (Keys.Route(this, e))
            return true;
        if (e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift && e.Key is Key.Up or Key.Down or Key.Left or Key.Right)
            ContinueStructuredCaret(e.Key);
        return false;
    }

    private void MoveStructuredElement(Key key)
    {
        if (structured is not { } source)
            return;
        var cursor = CaptureStructuredCursor();
        var tree = source.Tree;
        var current = tree[cursor.Element];
        var target = key switch
        {
            Key.Up => tree.Sibling(cursor.Element, -1),
            Key.Down => tree.Sibling(cursor.Element, 1),
            Key.Left when current.Parent >= 0 => current.Parent,
            Key.Right when current.CanFold => current.Children[0],
            _ => cursor.Element
        };
        if (target == cursor.Element)
            return;
        CancelStructuredCommand();
        structuredFolds = structuredFolds.Reveal(tree, target);
        MoveStructuredCaret(target, cursor.Caret);
    }

    private void MoveStructuredCaret(int target, int previous)
    {
        var position = structured!.Tree[target].Start;
        PlaceStructured(StructuredCursor.At(position, target), position, StructuredScreenY(previous));
    }

    private void ToggleStructured(int id)
    {
        if (structured is not { } source || !source.Tree[id].CanFold)
            return;
        CancelStructuredCommand();
        structuredNotice = null;
        var cursor = CaptureStructuredCursor();
        var position = cursor.Element == id ? cursor.Caret : source.Tree[id].Start;
        structuredFolds = structuredFolds.Set(id, !structuredFolds.IsExpanded(id));
        var next = cursor.Start == cursor.End ? StructuredCursor.At(position, id) : cursor with
        {
            Element = id,
            Caret = position
        };
        PlaceStructured(next, position, StructuredScreenY(position));
    }

    private void ClickStructuredFold(object? sender, PointerPressedEventArgs e)
    {
        if (structuredPage is not { } page || presenter == null || inputBlocked() ||
            e.KeyModifiers != KeyModifiers.None || !e.GetCurrentPoint(textContent).Properties.IsLeftButtonPressed)
            return;
        var hit = presenter.TextLayout.HitTestPoint(e.GetPosition(presenter));
        if (page.FoldAt(hit.TextPosition) is not { } id)
            return;
        textContent.Focus();
        ToggleStructured(id);
        e.Handled = true;
    }

    private void MoveStructuredPeer(Key key)
    {
        if (key is Key.Left or Key.Right)
            StartStructuredPeerCommand(key == Key.Left ? JsonPeerAction.Collapse : JsonPeerAction.Expand);
        else
            EnqueuePeerCommand(new((folds, tree, id, token) => folds.Navigate(tree, id, key == Key.Up ? -1 : 1, token), Move: true));
    }

    private void StartStructuredPeerCommand(JsonPeerAction action) => EnqueuePeerCommand(new(
        (folds, tree, id, token) => folds.Apply(tree, id, action, token), Move: false));

    private async void EnqueuePeerCommand(PeerCommand command)
    {
        peerCommands.Enqueue(command);
        if (processingPeers)
            return;
        processingPeers = true;
        try
        {
            while (peerCommands.TryDequeue(out var next))
                await RunPeerCommandAsync(next);
        }
        finally { processingPeers = false; }
    }

    private async Task RunPeerCommandAsync(PeerCommand command)
    {
        if (structured is not { } source)
            return;
        using var request = new CancellationTokenSource();
        structuredCommand = request;
        var folds = structuredFolds;
        var id = CaptureStructuredCursor().Element;
        structuredNotice = "Updating peers…";
        UpdateStructuredCue();
        try
        {
            var result = await Task.Run(() => command.Run(folds, source.Tree, id, request.Token), request.Token);
            if (request.IsCancellationRequested || structured != source)
                return;
            structuredNotice = DescribePeerResult(result, id, command.Move);
            ApplyStructuredPeerResult(result, id, command.Move);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally { if (structuredCommand == request) structuredCommand = null; }
    }

    private string? DescribePeerResult(JsonPeerResult result, int id, bool move)
    {
        if (!result.Available)
            return move ? "No peer group for this element" : "No peer layout for this element";
        if (result.Skipped > 0)
            return $"Skipped {result.Skipped:N0} {(result.Skipped == 1 ? "peer" : "peers")}";
        if (move)
            return result.Element == id ? "No further matching record" : null;
        return result.Folds == structuredFolds ? null : "Peer layout updated";
    }

    private void ApplyStructuredPeerResult(JsonPeerResult result, int id, bool move)
    {
        var cursor = CaptureStructuredCursor();
        if (move && cursor.Element != id)
        {
            structuredNotice = null;
            UpdateStructuredCue();
            return;
        }
        var changed = result.Folds != structuredFolds;
        structuredFolds = result.Folds;
        if (move && result.Element != id)
            MoveStructuredCaret(result.Element, cursor.Caret);
        else if (changed)
            PlaceStructured(cursor, cursor.Caret, StructuredScreenY(cursor.Caret));
        else
            UpdateStructuredCue();
    }

    private void CancelStructuredCommand()
    {
        peerCommands.Clear();
        structuredCommand?.Cancel();
        structuredNotice = null;
    }

    public void SelectAll()
    {
        if (structured is not { } source)
        {
            textContent.SelectAll();
            return;
        }
        var cursor = CaptureStructuredCursor();
        SetStructuredCursor(cursor with
        {
            Start = 0,
            End = source.Text.Length
        });
        UpdateStructuredCue();
    }

    public void Copy()
    {
        if (structured is not { } source)
        {
            textContent.Copy();
            return;
        }
        var cursor = CaptureStructuredCursor();
        if (cursor.Start == cursor.End || TopLevel.GetTopLevel(textContent)?.Clipboard is not { } clipboard)
            return;
        var start = Math.Min(cursor.Start, cursor.End);
        var end = Math.Max(cursor.Start, cursor.End);
        runExternal(() => clipboard.SetTextAsync(source.Text[start..end]));
    }
}
