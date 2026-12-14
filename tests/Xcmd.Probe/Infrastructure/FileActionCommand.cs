// @implements headless-verification
// @tests agent-session-file-actions, benchmark-file-action-recognition
using System.Text.Json;
using System.Text.Json.Serialization;
using Xcmd.Core.SessionFileActions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Infrastructure.SessionInspection.ToolCalls;

namespace Xcmd.Probe.Infrastructure;

internal static class FileActionCommand
{
    private sealed record CallFiles(string Call, IReadOnlyList<RecognizedFile> Files);
    private sealed record Score(int Matched, int Predicted, int Reference)
    {
        public decimal? Precision => Predicted > 0 ? (decimal)Matched / Predicted : null;
        public decimal? Recall => Reference > 0 ? (decimal)Matched / Reference : null;
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter<FileAction>() }
    };

    internal static int Run(string[] args)
    {
        if (args.Length < 2)
            return Usage();
        int limit = int.MaxValue;
        HashSet<int>? selected = null;
        string? reference = null;
        for (int i = 2; i < args.Length; i += 2)
        {
            if (i + 1 == args.Length)
                return Usage();
            var value = args[i + 1];
            switch (args[i])
            {
                case "--through-line" when int.TryParse(value, out limit) && limit > 0:
                    break;
                case "--calls":
                    selected = [];
                    foreach (var word in value.Split(','))
                    {
                        if (!int.TryParse(word, out var line) || line <= 0)
                            return Usage();
                        selected.Add(line);
                    }
                    break;
                case "--reference":
                    reference = value;
                    break;
                default:
                    return Usage();
            }
        }

        using var stream = new FileStream(args[1], FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var trace = FileActionTranscript.Read(Lines(reader, limit));
        var predictions = trace.Calls.Where(row => selected == null || selected.Contains(row.Line))
            .GroupBy(row => row.Line).SelectMany(group => group.Select((row, index) => new CallFiles(
                index == 0 ? $"{row.Line}" : $"{row.Line}.{index + 1}", FileActionRecognizer.Recognize(row.Call)))).ToArray();
        if (reference == null)
        {
            foreach (var row in predictions)
                Console.WriteLine(JsonSerializer.Serialize(row, Json));
        }
        else
        {
            var expected = File.ReadLines(reference).Where(line => !string.IsNullOrWhiteSpace(line))
                .Select(line => JsonSerializer.Deserialize<CallFiles>(line, Json) ?? throw new InvalidDataException("A reference row must be an object."))
                .Where(row =>
                {
                    var line = int.Parse(row.Call.Split('.')[0], System.Globalization.CultureInfo.InvariantCulture);
                    return line <= limit && (selected == null || selected.Contains(line));
                }).ToArray();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                Path = Compare(predictions, expected, _ => ""),
                Family = Compare(predictions, expected, file => file.Action switch
                {
                    FileAction.ReadFull or FileAction.ReadPart => "Read",
                    FileAction.WriteFull or FileAction.WritePart => "Write",
                    _ => null
                }),
                Action = Compare(predictions, expected, file => file.Action?.ToString())
            }, Json));
        }
        return 0;
    }

    private static Score Compare(CallFiles[] predicted, CallFiles[] expected, Func<RecognizedFile, string?> label)
    {
        HashSet<(string Call, string Path, string Label)> Keys(CallFiles[] rows) => rows
            .SelectMany(row => row.Files.Select(file => (row.Call, file.Path, Label: label(file))))
            .Where(item => item.Label != null).Select(item => (item.Call, item.Path, item.Label!)).ToHashSet();

        var actual = Keys(predicted);
        var reference = Keys(expected);
        return new(actual.Count(reference.Contains), actual.Count, reference.Count);
    }

    private static IEnumerable<string> Lines(StreamReader reader, int limit)
    {
        for (var i = 0; i < limit && reader.ReadLine() is { } line; i++)
            yield return line;
    }

    private static int Usage()
    {
        Console.Error.WriteLine("--file-actions TRANSCRIPT [--through-line N] [--calls N,N,...] [--reference JSONL]");
        return 2;
    }
}
