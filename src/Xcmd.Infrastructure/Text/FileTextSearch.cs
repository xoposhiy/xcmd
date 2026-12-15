// @implements streaming-reads
using System.Text;
using Xcmd.Core.Reader;

namespace Xcmd.Infrastructure.Text;

internal static class FileTextSearch
{
    public static async Task<FileTextMatch?> FindAsync(FileTextQuery query, CancellationToken token)
    {
        if (query.Text.Length is 0 or > 1024)
            throw new ArgumentException("Enter between 1 and 1024 characters to search.");
        var encoding = ViewerText.GetEncoding(query.CodePage);
        await using var stream = new FileStream(query.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var clamped = query with
        {
            Start = Math.Clamp(query.Start, 0, stream.Length)
        };
        var match = await ScanAsync(stream, encoding, clamped, token).ConfigureAwait(false);
        if (match != null)
            return match;
        if ((!query.Backward && clamped.Start == 0) || (query.Backward && clamped.Start == stream.Length))
            return null;
        stream.Position = 0;
        var wrapped = query with
        {
            Start = query.Backward ? stream.Length : 0
        };
        match = await ScanAsync(stream, encoding, wrapped, token).ConfigureAwait(false);
        return match == null ? null : match with
        {
            Wrapped = true
        };
    }

    private static async Task<FileTextMatch?> ScanAsync(FileStream stream, Encoding encoding, FileTextQuery query, CancellationToken token)
    {
        if (!query.Backward)
            stream.Position = query.Start;
        using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: false, bufferSize: 64 * 1024, leaveOpen: true);
        var chars = new char[16 * 1024];
        var carry = "";
        long offset = stream.Position;
        var search = new ChunkSearch(encoding, query);
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var count = await reader.ReadAsync(chars, token).ConfigureAwait(false);
            var text = carry + new string(chars, 0, count);
            if (search.TryFinish(text, offset, out var result))
                return result;
            if (count == 0)
                return search.Previous;
            var keep = CarryLength(text, query.Text.Length);
            offset += encoding.GetByteCount(text.AsSpan(0, text.Length - keep));
            carry = text[^keep..];
            if (query.Backward && offset >= query.Start)
                return search.Previous;
        }
    }

    // A forward search ends at the first match. A backward search ends at the last match before the start.
    private sealed class ChunkSearch(Encoding encoding, FileTextQuery query)
    {
        public FileTextMatch? Previous
        {
            get; private set;
        }

        public bool TryFinish(string text, long offset, out FileTextMatch? result)
        {
            var position = 0;
            while (position <= text.Length - query.Text.Length)
            {
                var found = text.IndexOf(query.Text, position, StringComparison.OrdinalIgnoreCase);
                if (found < 0)
                    break;
                var match = new FileTextMatch(offset + encoding.GetByteCount(text.AsSpan(0, found)), encoding.GetByteCount(text.AsSpan(found, query.Text.Length)));
                if (!query.Backward || match.Offset >= query.Start)
                {
                    result = query.Backward ? Previous : match;
                    return true;
                }
                Previous = match;
                position = found + 1;
            }
            result = null;
            return false;
        }
    }

    private static int CarryLength(string text, int queryLength)
    {
        var keep = Math.Min(queryLength - 1, text.Length);
        if (keep > 0 && char.IsLowSurrogate(text[text.Length - keep]) && text.Length > keep)
            keep++;
        var consumed = text.Length - keep;
        if (consumed > 0 && char.IsHighSurrogate(text[consumed - 1]))
            keep++;
        return keep;
    }
}
