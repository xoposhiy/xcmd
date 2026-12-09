// @implements agent-session-file-actions
namespace Xcmd.Core.SessionFileActions;

internal sealed class FileLifetimes(RecordedPaths paths)
{
    private sealed class Instance(int end, int line, bool owned, bool fresh)
    {
        internal readonly int End = end, Line = line;
        internal readonly bool Owned = owned, Fresh = fresh;
        internal bool Read;
    }

    private sealed class Entry
    {
        internal FileAction Actions;
        internal readonly HashSet<Instance> Instances = [];
        internal bool Ambiguous;
    }

    private readonly Dictionary<string, Instance> current = new(paths.Comparer);
    private readonly Dictionary<string, (int End, int Line)> absent = new(paths.Comparer), directories = new(paths.Comparer);
    private readonly Dictionary<string, (int End, HashSet<string> Names)> listings = new(paths.Comparer);
    private readonly SortedDictionary<int, Dictionary<string, Entry>> blocks = [];

    internal void Observe(FileActionCall call, FileEvidence evidence)
    {
        if (!blocks.TryGetValue(call.Block, out var block)) blocks[call.Block] = block = new(paths.Comparer);
        foreach (var observation in evidence.Items)
        {
            var (path, action, life, destination) = observation;
            var at = (call.End, call.Line);
            if (ObserveDirectoryOrAbsence(call, observation)) continue;

            if (!current.TryGetValue(path, out var instance) || life == Life.Create)
            {
                var fresh = Fresh(path, call);
                var owned = life == Life.Create || life == Life.None && fresh && action.HasFlag(FileAction.Edit);
                current[path] = instance = new(call.End, call.Line, owned, fresh);
            }
            Mark(block, instance, call, path, action);
            absent.Remove(path);
            if (life == Life.Move && destination != null)
            {
                Mark(block, instance, call, destination, FileAction.Edit);
                current[destination] = instance;
                absent.Remove(destination);
                if (paths.Comparer.Equals(path, destination)) continue;
            }
            if (life is Life.Delete or Life.Move) { current.Remove(path); absent[path] = at; }
        }
    }

    private static void Mark(Dictionary<string, Entry> block, Instance instance, FileActionCall call, string name, FileAction flags)
    {
        if (!block.TryGetValue(name, out var entry)) block[name] = entry = new();
        entry.Actions |= flags | FileAction.Locate;
        entry.Instances.Add(instance);
        if (instance.Owned && instance.End >= call.Line && instance.Line != call.Line)
        {
            if (instance.Fresh && call.Tool.Equals("Read", StringComparison.OrdinalIgnoreCase) && flags.HasFlag(FileAction.Read)) instance.Read = true;
            else entry.Ambiguous = true;
        }
        else if (flags.HasFlag(FileAction.Read)) instance.Read = true;
    }

    private bool Fresh(string path, FileActionCall call)
    {
        bool Prior((int End, int Line) time) => time.End < call.Line || time.Line == call.Line;
        return absent.TryGetValue(path, out var removed) && Prior(removed) ||
            directories.Any(d => path.Length > d.Key.Length && path[d.Key.Length] == '/' &&
                paths.Comparer.Equals(path[..d.Key.Length], d.Key) && Prior(d.Value));
    }

    private bool ObserveDirectoryOrAbsence(FileActionCall call, Observation observation)
    {
        var (path, _, life, destination) = observation;
        var at = (call.End, call.Line);
        if (life == Life.Listing && destination != null)
        {
            listings[path] = (call.End, destination.Split('\n').ToHashSet(paths.Comparer));
            return true;
        }
        if (life is Life.Directory or Life.EnsureDirectory)
        {
            var slash = path.LastIndexOf('/');
            var parent = slash < 0 ? "." : path[..slash];
            if (life == Life.Directory || listings.TryGetValue(parent, out var listing) && listing.End < call.Line && !listing.Names.Contains(path[(slash + 1)..]))
                directories[path] = at;
            return true;
        }
        if (life == Life.Absent) { current.Remove(path); absent[path] = at; return true; }

        return false;
    }

    internal IReadOnlyList<FileActionBlock> Blocks() => blocks.Select(pair =>
        new FileActionBlock(pair.Key, pair.Value.ToDictionary(p => p.Key, p => p.Value.Actions, paths.Comparer),
            pair.Value.Where(p => !p.Value.Ambiguous && p.Value.Instances.All(i => i.Owned && i.Read))
                .Select(p => p.Key).Order(StringComparer.Ordinal).ToArray())).ToArray();
}
