// @implements collect-file-action-dataset
using System.Text;

namespace Sminer.Collection;

/// <summary>Reads the text content of candidate files right after a call.</summary>
public static class Snapshots
{
    public const long MaxFileBytes = 1 << 20;
    public const long MaxCallBytes = 64L << 20;
    public const int MaxFiles = 3000;

    private const int BinaryProbeBytes = 8000;

    /// <summary>
    /// Returns the existing files among <paramref name="paths"/> with their text.
    /// The text is null for a file that is binary, too large, or over the call limit.
    /// Put the most important paths first.
    /// </summary>
    public static Dictionary<string, string?> Take(IEnumerable<string> paths)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var path in paths)
        {
            if (result.ContainsKey(path) || !File.Exists(path))
                continue;
            string? text = null;
            if (result.Count < MaxFiles && total < MaxCallBytes)
            {
                text = ReadText(path);
                total += text?.Length ?? 0;
            }
            result[path] = text;
        }
        return result;
    }

    private static string? ReadText(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > MaxFileBytes)
                return null;
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return Decode(bytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? Decode(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.AsSpan(0, Math.Min(bytes.Length, BinaryProbeBytes)).Contains((byte)0))
            return null;
        var start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, start, bytes.Length - start);
    }
}
