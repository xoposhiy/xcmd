// @implements collect-file-action-dataset
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sminer.Hooks;

public enum Agent
{
    Claude, Codex
}

/// <summary>
/// Adds and removes the collector hooks in the agent hook settings. Claude Code
/// and Codex CLI use the same layout: event, then matcher groups, then handlers.
/// The collector owns every handler whose command is exactly the hook command.
/// </summary>
public static class HookSettings
{
    public static readonly string[] Events = ["PreToolUse", "PostToolUse"];

    public const int TimeoutSeconds = 30;

    public static string SettingsPath(Agent agent, string home) => agent switch
    {
        Agent.Claude => Path.Combine(home, ".claude", "settings.json"),
        Agent.Codex => Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(home, ".codex"), "hooks.json"),
        _ => throw new ArgumentOutOfRangeException(nameof(agent)),
    };

    public static string HookCommand(string executable, Agent agent)
    {
        var path = executable.Replace('\\', '/');
        var quoted = path.Contains(' ') ? $"\"{path}\"" : path;
        return $"{quoted} hook {agent.ToString().ToLowerInvariant()}";
    }

    public static void Install(JsonObject settings, Agent agent, string command)
    {
        Uninstall(settings, command);
        var hooks = settings["hooks"] as JsonObject ?? new JsonObject();
        settings["hooks"] = hooks;
        foreach (var name in Events)
        {
            var groups = hooks[name] as JsonArray ?? new JsonArray();
            hooks[name] = groups;
            var group = new JsonObject();
            if (agent == Agent.Claude)
                group["matcher"] = "*";
            group["hooks"] = new JsonArray(new JsonObject
            {
                ["type"] = "command",
                ["command"] = command,
                ["timeout"] = TimeoutSeconds,
            });
            groups.Add(group);
        }
    }

    public static void Uninstall(JsonObject settings, string command)
    {
        if (settings["hooks"] is not JsonObject hooks)
            return;
        foreach (var name in Events)
        {
            if (hooks[name] is not JsonArray groups)
                continue;
            RemoveOwnHandlers(groups, command);
            if (groups.Count == 0)
                hooks.Remove(name);
        }
        if (hooks.Count == 0)
            settings.Remove("hooks");
    }

    private static void RemoveOwnHandlers(JsonArray groups, string command)
    {
        foreach (var group in groups.OfType<JsonObject>().ToList())
        {
            if (group["hooks"] is not JsonArray handlers)
                continue;
            foreach (var handler in handlers.OfType<JsonObject>().Where(h => IsOwn(h, command)).ToList())
                handlers.Remove(handler);
            if (handlers.Count == 0)
                groups.Remove(group);
        }
    }

    private static bool IsOwn(JsonObject handler, string command) =>
        handler["command"] is JsonValue value && value.TryGetValue(out string? text) && text == command;
}

/// <summary>Reads and writes the hook settings files.</summary>
public sealed class HookSettingsFiles(string home, string executable)
{
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public void InstallAll()
    {
        foreach (var agent in Enum.GetValues<Agent>())
            Change(agent, settings => HookSettings.Install(settings, agent, HookSettings.HookCommand(executable, agent)));
    }

    public void UninstallAll()
    {
        foreach (var agent in Enum.GetValues<Agent>())
            Change(agent, settings => HookSettings.Uninstall(settings, HookSettings.HookCommand(executable, agent)));
    }

    private void Change(Agent agent, Action<JsonObject> change)
    {
        var path = HookSettings.SettingsPath(agent, home);
        var exists = File.Exists(path);
        var text = exists ? File.ReadAllText(path) : "{}";
        var settings = JsonNode.Parse(text, documentOptions: Lenient) as JsonObject
            ?? throw new InvalidDataException($"{path} is not a JSON object.");
        var original = settings.ToJsonString(Indented);

        change(settings);
        var updated = settings.ToJsonString(Indented);
        if (updated == original)
            return;

        var backup = path + ".sminer-backup";
        if (exists && !File.Exists(backup))
            File.Copy(path, backup);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, updated + Environment.NewLine);
    }
}
