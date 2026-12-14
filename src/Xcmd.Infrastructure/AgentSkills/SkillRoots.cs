// @implements browse-agentic-skills
using System.Text.Json;
using Xcmd.Core.Browsing;
using Xcmd.Core.Skills;

namespace Xcmd.Infrastructure.AgentSkills;

internal sealed class SkillRoots(string home, string? codexHome, string? claudeHome, string? configHome, string? junieExtensions)
{
    private readonly string codex = ConfigPath(codexHome, home, ".codex");
    private readonly string claude = ConfigPath(claudeHome, home, ".claude");
    private readonly string config = ConfigPath(configHome, home, ".config");
    private readonly string extensions = ConfigPath(junieExtensions, home, ".junie/extensions");

    internal sealed record Root(string Path, string Label, string Agent, SkillSourceKind Kind);

    internal IEnumerable<Root> List(SkillScan scan)
    {
        var codexSkills = Skills(codex, "Codex");
        yield return RootAt(Path.Combine(codexSkills.Path, ".system"), "Codex", SkillSourceKind.BuiltIn);
        yield return codexSkills;
        yield return Skills(claude, "Claude");

        foreach (var directory in scan.Directories(home).Where(path => Path.GetFileName(path).StartsWith('.')))
            yield return Skills(directory, AgentName(Path.GetFileName(directory)));
        foreach (var directory in scan.Directories(config))
            yield return Skills(directory, AgentName(Path.GetFileName(directory)));
        yield return Skills(Path.Combine(home, ".pi/agent"), "Pi");
        foreach (var relative in new[] { ".gemini/antigravity", ".gemini/antigravity-cli", ".gemini/config" })
            yield return Skills(Path.Combine(home, relative), "Antigravity");

        foreach (var directory in CodexPlugins(scan))
            yield return Skills(directory, "Codex", SkillSourceKind.Plugin, "Codex plugin · " + Path.GetFileName(Path.GetDirectoryName(directory)));
        foreach (var (directory, name) in ClaudePlugins(scan))
            yield return Skills(directory, "Claude", SkillSourceKind.Plugin, "Claude plugin · " + name);
        foreach (var (directory, name) in JunieExtensions.List(scan, extensions))
            yield return Skills(directory, "Junie", SkillSourceKind.Plugin, "Junie extension · " + name);
    }

    private IEnumerable<string> CodexPlugins(SkillScan scan)
    {
        var cache = Path.Combine(codex, "plugins", "cache");
        foreach (var marketplace in scan.Directories(cache))
        {
            foreach (var plugin in scan.Directories(marketplace))
            {
                var version = scan.Directories(plugin).OrderByDescending(path => Path.GetFileName(path)!, Comparer<string>.Create(PanelRules.NaturalCompare)).FirstOrDefault();
                if (version != null)
                    yield return version;
            }
        }
    }

    private (string Path, string Name)[] ClaudePlugins(SkillScan scan)
    {
        var manifest = Path.Combine(claude, "plugins", "installed_plugins.json");
        if (!File.Exists(manifest))
            return [];
        return scan.Read(() =>
        {
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("plugins", out var plugins) || plugins.ValueKind != JsonValueKind.Object)
                throw new JsonException("Invalid Claude plugin inventory.");
            return plugins.EnumerateObject().Where(plugin => plugin.Value.ValueKind == JsonValueKind.Array)
                .SelectMany(plugin => plugin.Value.EnumerateArray().Select(entry => (Path: UserPluginPath(entry), plugin.Name)))
                .Where(entry => entry.Path != null).Select(entry => (entry.Path!, entry.Name)).ToArray();
        }, Array.Empty<(string, string)>());
    }

    private static string? UserPluginPath(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("scope", out var scope) ||
            scope.ValueKind != JsonValueKind.String || scope.GetString() != "user" ||
            !entry.TryGetProperty("installPath", out var path) || path.ValueKind != JsonValueKind.String)
            return null;
        var value = path.GetString()!;
        return Path.IsPathFullyQualified(value) ? value : null;
    }

    private Root Skills(string directory, string agent, SkillSourceKind kind = SkillSourceKind.Personal, string? source = null) =>
        RootAt(Path.Combine(directory, "skills"), agent, kind, source);

    private Root RootAt(string directory, string agent, SkillSourceKind kind, string? source = null)
    {
        var path = Path.GetFullPath(directory);
        var relative = Path.GetRelativePath(home, path);
        var label = Path.IsPathRooted(relative) || relative.StartsWith("..", StringComparison.Ordinal)
            ? path : "~/" + relative.Replace('\\', '/');
        return new Root(path, source ?? label, agent, kind);
    }

    private static string AgentName(string folder) => folder.ToLowerInvariant() switch
    {
        ".claude" => "Claude",
        ".codex" => "Codex",
        ".junie" => "Junie",
        ".cursor" => "Cursor",
        ".gemini" => "Gemini",
        ".copilot" => "Copilot",
        ".opencode" or "opencode" => "OpenCode",
        ".pi" => "Pi",
        _ => folder
    };

    private static string ConfigPath(string? configured, string home, string fallback) =>
        Path.IsPathFullyQualified(configured ?? "") ? configured! : Path.Combine(home, fallback);
}
