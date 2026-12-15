// @implements agent-session-file-spending, agent-session-orientation
using Xcmd.Core.Sessions;
using Xcmd.Core.Browsing;

namespace Xcmd.Desktop.Features.Viewer.Inspector.Files;

internal sealed record SessionFileLine(string Path, string Label, string? Number, SessionContextByAction Context,
    int Depth, bool Folder = false, bool Open = false, SessionFileKind Kind = SessionFileKind.Other, bool Ignored = false);

/// <summary>Turns the files of the selected scope into the lines of the file tree or the read order list.</summary>
internal sealed class SessionFileLines
{
    private static readonly IComparer<string> NameOrder = Comparer<string>.Create(PanelRules.NaturalCompare);
    private readonly Dictionary<string, bool> folderStates = [];

    internal IReadOnlySet<string> Ignored { get; set; } = new HashSet<string>();
    internal decimal ScopeContext
    {
        get; set;
    }

    internal void ForgetFolderStates() => folderStates.Clear();

    internal void Toggle(SessionFileLine folder) => folderStates[folder.Path] = !folder.Open;

    internal bool IsIgnored(SessionActivityFile file) => !file.External && Ignored.Contains(file.Path);

    internal SessionFileLine[] ReadOrder(IEnumerable<SessionActivityFile> shown) => shown
        .OrderByDescending(file => file.WasRead).ThenBy(file => file.ActivityOrder).Select(file => File(file, file.Path, 0)).ToArray();

    internal IEnumerable<SessionFileLine> Tree(IEnumerable<SessionActivityFile> shown)
    {
        foreach (var group in shown.GroupBy(file => file.External).OrderBy(group => group.Key))
        {
            var root = group.Key ? "external" : "repo";
            var members = group.ToArray();
            var read = members.Count(file => file.WasRead);
            var written = members.Count(file => file.Writes > 0);
            yield return new(root, $"{root}  ·  {FileCount(read)} read · {FileCount(written)} written", null, default, -1);
            foreach (var row in Children(root, members, 0, 0))
                yield return row;
        }
    }

    private IEnumerable<SessionFileLine> Children(string root, IReadOnlyList<SessionActivityFile> filesAtLevel, int offset, int depth)
    {
        var groups = filesAtLevel.GroupBy(file => Segment(file.Path, offset))
            .OrderByDescending(group => group.Key.EndsWith('/'))
            .ThenBy(group => group.Key.TrimEnd('/'), NameOrder);
        foreach (var group in groups)
        {
            var children = group.ToArray();
            if (children.Length == 1 && offset + group.Key.Length == children[0].Path.Length)
            {
                yield return File(children[0], group.Key, depth);
                continue;
            }

            var (label, next) = JoinSingleFolders(children, group.Key, offset + group.Key.Length);
            var folder = Folder(root + "/" + children[0].Path[..next], label, children, depth);
            yield return folder;
            if (folder.Open)
                foreach (var row in Children(root, children, next, depth + 1))
                    yield return row;
        }
    }

    // A chain of folders that hold only one folder each is shown as one line.
    private static (string Label, int Next) JoinSingleFolders(SessionActivityFile[] children, string label, int next)
    {
        while (children.All(file => file.Path.Length > next) && SameFolder(children, next) is { } segment)
        {
            label += segment;
            next += segment.Length;
        }
        return (label, next);
    }

    private SessionFileLine Folder(string path, string label, SessionActivityFile[] children, int depth)
    {
        var context = Sum(children);
        var open = folderStates.GetValueOrDefault(path, SessionActivityFiles.OpenFolderByDefault(context.Read, ScopeContext));
        var name = label == "/" ? label : label.TrimEnd('/');
        return new(path, name, null, context, depth, Folder: true, Open: open);
    }

    private static string? SameFolder(IEnumerable<SessionActivityFile> children, int offset)
    {
        var shared = children.Select(file => Segment(file.Path, offset)).Distinct().Take(2).ToArray();
        return shared.Length == 1 && shared[0].EndsWith('/') ? shared[0] : null;
    }

    private static string Segment(string path, int offset)
    {
        var slash = path.IndexOf('/', offset);
        return slash < 0 ? path[offset..] : path[offset..(slash + 1)];
    }

    private static SessionContextByAction Sum(IEnumerable<SessionActivityFile> set) =>
        set.Aggregate(default(SessionContextByAction), (sum, file) => sum + file.Context);

    private SessionFileLine File(SessionActivityFile file, string label, int depth) =>
        new(file.Path, label, file.ToolBatchNumber, file.Context, depth,
            Kind: file.Kind, Ignored: IsIgnored(file));

    private static string FileCount(int count) => $"{count:N0} {(count == 1 ? "file" : "files")}";
}
