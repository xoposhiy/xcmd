// @implements agent-session-file-spending, agent-session-orientation
namespace Xcmd.Core.Sessions;

public enum SessionFileKind
{
    Source, Tests, Docs, Other
}

public sealed record SessionActivityFile(string Path, SessionFileKind Kind, int Reads, int Writes,
    string ToolBatchNumber, int ActivityOrder)
{
    public bool WasRead => Reads > 0;
    public SessionContextByAction Context
    {
        get; init;
    }

    public bool External => Path.StartsWith('/') || Path.StartsWith("~/", StringComparison.Ordinal) ||
        Path.StartsWith('%') || (Path.Length > 2 && Path[1] == ':');
}

public static class SessionActivityFiles
{
    private const decimal FolderReadShare = 0.1m;

    private static readonly HashSet<string> SourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "c", "cc", "cpp", "cs", "fs", "go", "h", "hpp", "java", "js", "jsx", "kt", "lua", "m", "php",
        "ps1", "py", "rb", "rs", "sh", "sql", "swift", "ts", "tsx", "vb", "xaml", "axaml", "html", "css"
    };

    public static bool OpenFolderByDefault(decimal folderReadContext, decimal scopeContext) =>
        folderReadContext > scopeContext * FolderReadShare;

    public static IReadOnlyList<SessionActivityFile> For(SessionTrace trace, IEnumerable<SessionResponseActivity> responses,
        IReadOnlyDictionary<TraceCall, SessionContextByAction>? callContext = null)
    {
        var events = responses.SelectMany(entry => entry.Calls.Where(call => call.Completed)
                .SelectMany(call => FileEvents(trace, call, callContext?.GetValueOrDefault(call) ?? default)
                    .Select(action => (entry, call, action.File, action.Tokens))))
            .OrderBy(item => item.call.Start).ThenBy(item => item.call.EmissionOrder)
            .Select((item, index) => (item.entry, item.File, item.Tokens, order: index));
        return events.GroupBy(item => trace.FileKey(item.File.Path)).Select(group =>
        {
            var path = group.First().File.Path;
            var reads = group.Where(item => item.File.Action == "Read").ToArray();
            var first = reads.Length > 0 ? reads[0] : group.First();
            return new SessionActivityFile(path, Kind(path), reads.Length, group.Count() - reads.Length,
                first.entry.ToolBatchNumber ?? first.entry.Number, first.order)
            {
                Context = group.Aggregate(default(SessionContextByAction), (sum, item) => sum + item.Tokens)
            };
        }).ToArray();
    }

    private static IEnumerable<(TraceFile File, SessionContextByAction Tokens)> FileEvents(
        SessionTrace trace, TraceCall call, SessionContextByAction context)
    {
        var files = call.Files.Where(file => file.Action is "Read" or "Edit")
            .DistinctBy(file => (trace.FileKey(file.Path), file.Action)).ToArray();
        var read = Shares(files, "Read", context.Read);
        var write = Shares(files, "Edit", context.Write);
        foreach (var file in files)
        {
            var path = trace.FileKey(file.Path);
            var share = (file.Action == "Read" ? read : write).Remove(path, out var value) ? value : 0;
            yield return (file, file.Action == "Read" ? new(share, 0, 0) : new(0, share, 0));
        }

        Dictionary<string, decimal> Shares(IEnumerable<TraceFile> events, string action, decimal total)
        {
            var shares = new Dictionary<string, decimal>();
            if (total == 0)
                return shares;
            var paths = events.Where(file => file.Action == action).Select(file => trace.FileKey(file.Path)).Distinct().ToArray();
            if (paths.Length == 0)
                return shares;
            var share = total / paths.Length;
            for (var index = 0; index < paths.Length - 1; index++)
                shares.Add(paths[index], share);
            shares.Add(paths[^1], total - share * (paths.Length - 1));
            return shares;
        }
    }

    private static SessionFileKind Kind(string path)
    {
        var parts = path.Split('/');
        var leaf = parts[^1];
        var dot = leaf.LastIndexOf('.');
        var extension = dot >= 0 ? leaf[(dot + 1)..] : "";
        if (extension.ToLowerInvariant() is "md" or "mdx" or "rst" or "adoc" ||
            parts.Any(value => value.Equals("docs", StringComparison.OrdinalIgnoreCase)))
            return SessionFileKind.Docs;
        if (parts.Any(value => value.ToLowerInvariant() is "tests" or "test" or "__tests__" or "spec" ||
            value.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase)) ||
            leaf.Contains(".test.", StringComparison.OrdinalIgnoreCase) || leaf.Contains(".spec.", StringComparison.OrdinalIgnoreCase))
            return SessionFileKind.Tests;
        return SourceExtensions.Contains(extension) ? SessionFileKind.Source : SessionFileKind.Other;
    }
}
