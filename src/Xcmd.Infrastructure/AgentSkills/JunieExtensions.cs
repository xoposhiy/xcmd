// @implements browse-agentic-skills
using System.Text.Json;

namespace Xcmd.Infrastructure.AgentSkills;

internal static class JunieExtensions
{
    internal static (string Path, string Name)[] List(SkillScan scan, string root)
    {
        var manifest = Path.Combine(root, "extensions.json");
        if (!File.Exists(manifest))
            return [];
        return scan.Read(() =>
        {
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new JsonException("Invalid Junie extension inventory.");
            return document.RootElement.EnumerateObject().Where(market => IsFolderName(market.Name))
                .SelectMany(market => InstalledNames(market.Value).Select(name => (Path.Combine(root, market.Name, name), name)))
                .ToArray();
        }, Array.Empty<(string, string)>());
    }

    private static IEnumerable<string> InstalledNames(JsonElement market)
    {
        if (market.ValueKind != JsonValueKind.Object || !market.TryGetProperty("extensions", out var names) ||
            names.ValueKind != JsonValueKind.Array)
            return [];
        return names.EnumerateArray().Where(name => name.ValueKind == JsonValueKind.String)
            .Select(name => name.GetString()!).Where(IsFolderName);
    }

    private static bool IsFolderName(string name) =>
        name.Length > 0 && name is not ("." or "..") && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
}
