// @implements benchmark-file-action-recognition
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sminer.Transcripts;

namespace Sminer.Benchmark;

internal sealed record InputFile(int Bytes, int EndBytesIgnored, string Sha256, DateTime LastModifiedUtc);
internal sealed record BenchmarkCall(CallKey Key, string Transcript, string Tool, JsonObject Source);

internal sealed class BenchmarkInputs(string root, IReadOnlyDictionary<string, InputFile>? saved, bool refreshTranscripts)
{
    public SortedDictionary<string, InputFile> Files { get; } = new(StringComparer.Ordinal);

    private IEnumerable<string> CallFiles() => (saved?.Keys ??
        Directory.EnumerateFiles(Path.Combine(root, "calls"), "*.jsonl").Select(path => "calls/" + Path.GetFileName(path)))
        .Where(path => path.StartsWith("calls/", StringComparison.Ordinal) && path.EndsWith(".jsonl", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal);

    public (Dictionary<CallKey, BenchmarkCall> Calls, List<CallKey> Duplicates) ReadCalls()
    {
        var calls = new Dictionary<CallKey, BenchmarkCall>();
        var duplicates = new List<CallKey>();
        foreach (var file in CallFiles())
            foreach (var row in Rows(Read(file)!))
            {
                var key = CallKey.From(row) ?? throw new InvalidDataException($"Call has no identity in {file}.");
                var transcript = JsonStrings.Value(row["transcript"]);
                if (string.IsNullOrEmpty(transcript))
                    throw new InvalidDataException($"Call has no transcript path in {file}.");
                if (calls.ContainsKey(key))
                    duplicates.Add(key);
                calls[key] = new(key, transcript, JsonStrings.Value(row["tool"]) ?? "", row);
            }
        return (calls, duplicates);
    }

    public byte[]? Read(string relative, bool transcript = false)
    {
        var path = DatasetPath(relative);
        InputFile? expected = null;
        if (saved != null && !(transcript && refreshTranscripts) && !saved.TryGetValue(relative, out expected))
            return transcript ? null : throw new InvalidDataException($"Summary has no input for {relative}.");
        if (transcript && expected == null && !File.Exists(path))
            return null;
        return ReadStableCopy(relative, path, expected);
    }

    private string DatasetPath(string relative)
    {
        var path = Path.GetFullPath(relative, root);
        if (Path.IsPathRooted(relative) || Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar)[0] == "..")
            throw new InvalidDataException($"Input path is outside the dataset: {relative}");
        return path;
    }

    private byte[] ReadStableCopy(string relative, string path, InputFile? expected)
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            if (TryRead(path, expected, out var data, out var modified))
            {
                var length = Array.LastIndexOf(data, (byte)'\n') + 1;
                var bytes = data.AsSpan(0, length);
                var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
                if (expected != null && !hash.Equals(expected.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Snapshot input changed: {relative}");
                Files[relative] = new(length, data.Length - length, hash, modified);
                return bytes.ToArray();
            }
            Thread.Sleep(125);
        }
        throw new IOException($"Could not read a stable copy of {relative}.");
    }

    public static IEnumerable<string> Lines(byte[] data)
    {
        using var reader = new StreamReader(new MemoryStream(data), Encoding.UTF8);
        while (reader.ReadLine() is { } line)
            yield return line;
    }

    public static IEnumerable<JsonObject> Rows(byte[] data) => Lines(data)
        .Where(line => !string.IsNullOrWhiteSpace(line))
        .Select(line => JsonNode.Parse(line) as JsonObject ?? throw new InvalidDataException("A call row must be an object."));

    public static IReadOnlyDictionary<string, InputFile> SavedFiles(JsonNode? summary) =>
        summary?["inputs"]?.Deserialize<Dictionary<string, InputFile>>(JsonSerializerOptions.Web)
        ?? throw new InvalidDataException("Summary has no saved inputs.");

    private static bool TryRead(string path, InputFile? input, out byte[] data, out DateTime modified)
    {
        data = [];
        modified = default;
        try
        {
            var file = new FileInfo(path);
            var length = file.Length;
            var stamp = file.LastWriteTimeUtc;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            data = new byte[input?.Bytes ?? checked((int)length)];
            stream.ReadExactly(data);
            file.Refresh();
            modified = file.LastWriteTimeUtc;
            return input != null || (file.Length == length && modified == stamp);
        }
        catch (IOException)
        {
            return false;
        }
    }
}
