// @implements collect-file-action-dataset, benchmark-file-action-recognition
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sminer.Hooks;

namespace Sminer.Dataset;

/// <summary>The dataset directory: labeled calls, dropped calls, and copies of session files.</summary>
public sealed class DatasetStore(string root, AgentHomes homes)
{
    public static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly Lock gate = new();
    private readonly Dictionary<string, (long Length, DateTime Modified)> copied = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> dirty = new(StringComparer.OrdinalIgnoreCase);

    public string Root { get; } = Path.GetFullPath(root);
    public AgentHomes Homes => homes;
    public string CallsDirectory => Path.Combine(Root, "calls");
    public string DroppedFile => Path.Combine(Root, "dropped.jsonl");
    public string LogFile => Path.Combine(Root, "collector.log");

    public void AppendCall(JsonObject call) =>
        Append(Path.Combine(CallsDirectory, $"{DateTime.Now:yyyy-MM-dd}.jsonl"), call);

    public void AppendDropped(JsonObject call) => Append(DroppedFile, call);

    /// <summary>The labeled calls in the dataset and the files with a label in them, for each agent.</summary>
    public Dictionary<Agent, (int Calls, int Files)> CountCalls()
    {
        var counts = Enum.GetValues<Agent>().ToDictionary(agent => agent, _ => (Calls: 0, Files: 0));
        if (!Directory.Exists(CallsDirectory))
            return counts;
        foreach (var file in Directory.EnumerateFiles(CallsDirectory, "*.jsonl"))
            foreach (var line in File.ReadLines(file))
            {
                if (line.Length == 0 || JsonNode.Parse(line) is not JsonObject call)
                    continue;
                if (!Enum.TryParse<Agent>(call["agent"]?.GetValue<string>(), out var agent))
                    continue;
                var files = (call["labels"] as JsonArray ?? [])
                    .Select(label => label?["path"]?.GetValue<string>())
                    .OfType<string>()
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();
                counts[agent] = (counts[agent].Calls + 1, counts[agent].Files + files);
            }
        return counts;
    }

    public string SnapshotsDirectory => Path.Combine(Root, "snapshots");

    /// <summary>Stores a file content once and returns its hash. Calls that saw the same content share the file.</summary>
    public string SaveSnapshot(string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var file = SnapshotFile(hash);
        lock (gate)
        {
            if (!File.Exists(file))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                var temporary = file + ".tmp";
                File.WriteAllBytes(temporary, bytes);
                File.Move(temporary, file, overwrite: true);
            }
        }
        return hash;
    }

    public string? LoadSnapshot(string hash)
    {
        if (hash.Length != 64 || !hash.All(char.IsAsciiHexDigitLower))
            return null;
        var file = SnapshotFile(hash);
        return File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8) : null;
    }

    private string SnapshotFile(string hash) => Path.Combine(SnapshotsDirectory, hash[..2], hash + ".txt");

    public void Log(string line)
    {
        lock (gate)
        {
            Directory.CreateDirectory(Root);
            File.AppendAllText(LogFile, $"{DateTime.Now:O} {line}{Environment.NewLine}");
        }
    }

    /// <summary>The path of the session file copy, relative to the dataset root, with forward slashes.</summary>
    public string CopyPath(Agent agent, string sourceFile)
    {
        var (baseDirectory, folder) = agent == Agent.Claude
            ? (homes.ClaudeProjects, "sessions/claude")
            : (homes.CodexHome, "sessions/codex");
        var relative = Path.GetRelativePath(baseDirectory, sourceFile);
        if (relative.StartsWith("..") || Path.IsPathRooted(relative))
            relative = Path.Combine("other", Path.GetFileName(sourceFile));
        return $"{folder}/{relative.Replace('\\', '/')}";
    }

    public void MarkSessionFiles(Agent agent, IEnumerable<string> sourceFiles)
    {
        lock (gate)
            foreach (var file in sourceFiles)
                dirty.Add($"{agent}|{file}");
    }

    /// <summary>Copies the marked session files that changed since the last copy.</summary>
    public void CopySessions()
    {
        List<string> files;
        lock (gate)
        {
            files = [.. dirty];
            dirty.Clear();
        }
        foreach (var entry in files)
            CopySession(entry);
    }

    private void CopySession(string entry)
    {
        var separator = entry.IndexOf('|');
        var agent = Enum.Parse<Agent>(entry[..separator]);
        var source = entry[(separator + 1)..];
        try
        {
            if (!ChangedState(source, out var state))
                return;
            CopySessionFile(agent, source);
            lock (gate)
                copied[source] = state;
        }
        catch (IOException exception)
        {
            Log($"copy failed {source}: {exception.Message}");
            lock (gate)
                dirty.Add(entry);
        }
    }

    private bool ChangedState(string source, out (long Length, DateTime Modified) state)
    {
        var info = new FileInfo(source);
        if (!info.Exists)
        {
            state = default;
            return false;
        }
        state = (info.Length, info.LastWriteTimeUtc);
        lock (gate)
            return !copied.TryGetValue(source, out var last) || last != state;
    }

    private void CopySessionFile(Agent agent, string source)
    {
        var target = Path.Combine(Root, CopyPath(agent, source));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var output = new FileStream(target, FileMode.Create, FileAccess.Write);
        input.CopyTo(output);
    }

    private void Append(string file, JsonObject record)
    {
        var line = record.ToJsonString(Json) + Environment.NewLine;
        lock (gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.AppendAllText(file, line);
        }
    }
}
