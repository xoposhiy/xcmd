// @implements headless-verification
// @tests agent-session-file-actions
using System.Text.Json;
using Xcmd.Core.SessionFileActions;
using Xcmd.Infrastructure;

namespace Xcmd.Probe.Infrastructure;

internal static class FileActionCommand
{
    internal static int Run(string[] args)
    {
        if (args.Length < 2) return Usage();
        int limit = int.MaxValue;
        HashSet<int>? selected = null;
        string? home = null, gitRoot = null;
        for (int i = 2; i < args.Length; i += 2)
        {
            if (i + 1 == args.Length) return Usage();
            var value = args[i + 1];
            switch (args[i])
            {
                case "--through-line" when int.TryParse(value, out limit) && limit > 0: break;
                case "--calls":
                    selected = [];
                    foreach (var word in value.Split(',')) { if (!int.TryParse(word, out var line) || line <= 0) return Usage(); selected.Add(line); }
                    break;
                case "--home": home = value; break;
                case "--git-root": gitRoot = value; break;
                default: return Usage();
            }
        }
        using var stream = new FileStream(args[1], FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var trace = FileActionTranscript.Read(Lines(reader, limit));
        var calls = trace.Calls.Select(c => selected == null || selected.Contains(c.Line) ? c : c with { Block = -c.Line });
        var result = new FileActionSession(trace.Root, home, gitRoot).Analyze(calls);
        foreach (var block in result.Where(b => b.Boundary >= 0))
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                boundary = block.Boundary,
                files = block.Files.OrderBy(f => f.Key, StringComparer.Ordinal).ToDictionary(f => f.Key, f => Labels(f.Value)),
                created_then_read = block.CreatedThenRead
            }));
        return 0;
    }

    private static string[] Labels(FileAction value) => Enum.GetValues<FileAction>().Where(v => value.HasFlag(v))
        .Select(v => v.ToString().ToLowerInvariant()).Order(StringComparer.Ordinal).ToArray();

    private static IEnumerable<string> Lines(StreamReader reader, int limit)
    {
        for (var i = 0; i < limit && reader.ReadLine() is { } line; i++) yield return line;
    }

    private static int Usage()
    {
        Console.Error.WriteLine("--file-actions TRANSCRIPT [--through-line N] [--calls N,N,...] [--home PATH] [--git-root PATH]");
        return 2;
    }
}
