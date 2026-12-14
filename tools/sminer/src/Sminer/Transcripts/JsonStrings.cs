// @implements collect-file-action-dataset, benchmark-file-action-recognition
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sminer.Transcripts;

public static class JsonStrings
{
    /// <summary>Appends every string under <paramref name="node"/> as a line. Strings that hold JSON are decoded first.</summary>
    public static void Append(JsonNode? node, StringBuilder target)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (_, value) in obj)
                    Append(value, target);
                break;
            case JsonArray array:
                foreach (var value in array)
                    Append(value, target);
                break;
            case JsonValue value when value.TryGetValue(out string? text):
                if (Embedded(text) is { } embedded)
                    Append(embedded, target);
                else
                    target.Append(text).Append('\n');
                break;
        }
    }

    public static string Text(params JsonNode?[] nodes)
    {
        var builder = new StringBuilder();
        foreach (var node in nodes)
            Append(node, builder);
        return builder.ToString();
    }

    public static string? Value(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static JsonNode? Embedded(string text)
    {
        var trimmed = text.AsSpan().TrimStart();
        if (trimmed.Length < 2 || trimmed[0] is not ('{' or '['))
            return null;
        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException) { return null; }
    }
}
