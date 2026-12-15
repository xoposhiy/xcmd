// @implements choose-view-mode, find-viewer-text
using System.Collections.Immutable;

namespace Xcmd.Core.StructuredJson;

public enum JsonPeerAction
{
    Collapse, Expand, ApplyLayout
}

public sealed record StructuredJsonFolds(ImmutableHashSet<int> Expanded, ImmutableHashSet<int> SearchExpanded)
{
    public static StructuredJsonFolds Initial { get; } = new([0], []);

    public bool IsExpanded(int id) => Expanded.Contains(id) || SearchExpanded.Contains(id);

    public StructuredJsonFolds Set(int id, bool expanded) => new(
        expanded ? Expanded.Add(id) : Expanded.Remove(id), SearchExpanded.Remove(id));

    public StructuredJsonFolds Reveal(StructuredJsonTree tree, int id) =>
        this with
        {
            Expanded = Expanded.Union(tree.Ancestors(id).Where(ancestor => !SearchExpanded.Contains(ancestor)))
        };

    public StructuredJsonFolds RevealSearch(IEnumerable<int> containers) =>
        this with
        {
            SearchExpanded = containers.ToImmutableHashSet().Except(Expanded)
        };

    public StructuredJsonFolds ClearSearch() => this with { SearchExpanded = SearchExpanded.Clear() };

    public JsonPeerResult Navigate(StructuredJsonTree tree, int id, int direction, CancellationToken token)
    {
        var group = tree.PeerGroup(id, includeObjectRecords: true);
        if (group == null)
            return new(this, id, 0, false);
        var skipped = 0;
        var count = tree[group.Container].Children.Count;
        for (var index = tree[group.Item].Index + direction; index >= 0 && index < count; index += direction)
        {
            token.ThrowIfCancellationRequested();
            var target = tree.ResolvePeer(group, index);
            if (target >= 0)
                return new(Reveal(tree, target), target, skipped, true);
            skipped++;
        }
        return new(this, id, skipped, true);
    }

    public JsonPeerResult Apply(StructuredJsonTree tree, int id, JsonPeerAction action, CancellationToken token)
    {
        var group = tree.PeerGroup(id);
        if (group == null || action == JsonPeerAction.ApplyLayout && !tree[id].IsContainer)
            return new(this, id, 0, false);

        var edits = new FoldEdits(this, tree, token);
        var skipped = 0;
        var count = tree[group.Container].Children.Count;
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            if (action == JsonPeerAction.ApplyLayout && index == tree[group.Item].Index)
                continue;
            if (!edits.Apply(action, id, tree.ResolvePeer(group, index)))
                skipped++;
        }
        return new(edits.ToFolds(), id, skipped, true);
    }

    // Fold changes for the peers of one container. The changes start from the current folds.
    private sealed class FoldEdits(StructuredJsonFolds folds, StructuredJsonTree tree, CancellationToken token)
    {
        private readonly ImmutableHashSet<int>.Builder expanded = folds.Expanded.ToBuilder();
        private readonly ImmutableHashSet<int>.Builder searchExpanded = folds.SearchExpanded.ToBuilder();

        public StructuredJsonFolds ToFolds() => new(expanded.ToImmutable(), searchExpanded.ToImmutable());

        // Returns false when the target is not a container or its layout differs from the source.
        public bool Apply(JsonPeerAction action, int source, int target)
        {
            if (target < 0 || !tree[target].IsContainer)
                return false;
            if (action == JsonPeerAction.ApplyLayout)
                return CopyLayout(source, target);
            if (tree[target].CanFold)
                Set(target, action == JsonPeerAction.Expand);
            return true;
        }

        private bool CopyLayout(int source, int target)
        {
            var pairs = new Stack<(int Source, int Target)>();
            pairs.Push((source, target));
            var complete = true;
            while (pairs.TryPop(out var pair))
            {
                token.ThrowIfCancellationRequested();
                if (pair.Target < 0 || tree[pair.Source].Kind != tree[pair.Target].Kind)
                {
                    complete = false;
                    continue;
                }
                if (tree[pair.Target].CanFold)
                    Set(pair.Target, tree[pair.Source].CanFold && folds.IsExpanded(pair.Source));
                foreach (var child in tree[pair.Source].Children)
                {
                    token.ThrowIfCancellationRequested();
                    if (tree[child].IsContainer)
                        pairs.Push((child, tree.MatchingChild(pair.Target, child)));
                }
            }
            return complete;
        }

        private void Set(int id, bool isExpanded)
        {
            if (isExpanded)
                expanded.Add(id);
            else
                expanded.Remove(id);
            searchExpanded.Remove(id);
        }
    }
}

public sealed record JsonPeerResult(StructuredJsonFolds Folds, int Element, int Skipped, bool Available);
