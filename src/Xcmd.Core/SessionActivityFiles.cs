// @implements agent-session-file-spending, agent-session-orientation
namespace Xcmd.Core;

public enum SessionFileKind { Source, Tests, Docs, Other }

public sealed record SessionActivityFile(string Path, SessionFileKind Kind, int Reads, int Writes,
    string ToolBatchNumber, int ActivityOrder)
{
    public bool WasRead => Reads > 0;

    public bool External => Path.StartsWith('/') || Path.StartsWith("~/", StringComparison.Ordinal) ||
        Path.StartsWith('%') || (Path.Length > 2 && Path[1] == ':');
}

public static class SessionActivityFiles
{
    private static readonly HashSet<string> SourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "c", "cc", "cpp", "cs", "fs", "go", "h", "hpp", "java", "js", "jsx", "kt", "lua", "m", "php",
        "ps1", "py", "rb", "rs", "sh", "sql", "swift", "ts", "tsx", "vb", "xaml", "axaml", "html", "css"
    };

    public static IReadOnlyList<SessionActivityFile> For(SessionTrace trace, IEnumerable<SessionResponseActivity> responses)
    {
        var events = responses.SelectMany(entry => entry.Calls.Where(call => call.Completed)
                .SelectMany(call => call.Files.Where(file => file.Action is "Read" or "Edit").Select(file => (entry, call, file))))
            .OrderBy(item => item.call.Start).ThenBy(item => item.call.EmissionOrder)
            .Select((item, index) => (item.entry, item.file, order: index));
        return events.GroupBy(item => trace.FileKey(item.file.Path)).Select(group =>
        {
            var path = group.First().file.Path;
            var reads = group.Where(item => item.file.Action == "Read").ToArray();
            var first = reads.Length > 0 ? reads[0] : group.First();
            return new SessionActivityFile(path, Kind(path), reads.Length, group.Count() - reads.Length,
                first.entry.ToolBatchNumber ?? first.entry.Number, first.order);
        }).ToArray();
    }

    private static SessionFileKind Kind(string path)
    {
        var parts = path.Split('/');
        var leaf = parts[^1];
        var dot = leaf.LastIndexOf('.');
        var extension = dot >= 0 ? leaf[(dot + 1)..] : "";
        if (extension.ToLowerInvariant() is "md" or "mdx" or "rst" or "adoc" ||
            parts.Any(value => value.Equals("docs", StringComparison.OrdinalIgnoreCase))) return SessionFileKind.Docs;
        if (parts.Any(value => value.ToLowerInvariant() is "tests" or "test" or "__tests__" or "spec" ||
            value.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase)) ||
            leaf.Contains(".test.", StringComparison.OrdinalIgnoreCase) || leaf.Contains(".spec.", StringComparison.OrdinalIgnoreCase))
            return SessionFileKind.Tests;
        return SourceExtensions.Contains(extension) ? SessionFileKind.Source : SessionFileKind.Other;
    }
}
