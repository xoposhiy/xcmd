// @tests collect-file-action-dataset
using System.Text.Json.Nodes;
using Sminer.Hooks;

namespace Sminer.Tests;

public class HookSettingsTests
{
    private const string Command = "C:/tools/sminer.exe hook claude";

    private static JsonObject Settings(string json) => JsonNode.Parse(json)!.AsObject();

    private static readonly string UserSettings = """
        {
          "model": "opus",
          "hooks": {
            "PreToolUse": [ { "matcher": "Bash", "hooks": [ { "type": "command", "command": "my-check" } ] } ]
          }
        }
        """;

    [Fact]
    public void Install_adds_the_hook_to_both_events_and_keeps_user_hooks()
    {
        var settings = Settings(UserSettings);

        HookSettings.Install(settings, Agent.Claude, Command);

        Assert.Equal("opus", settings["model"]!.GetValue<string>());
        Assert.Equal(2, settings["hooks"]!["PreToolUse"]!.AsArray().Count);
        Assert.Single(settings["hooks"]!["PostToolUse"]!.AsArray());
        Assert.Contains(Command, settings.ToJsonString());
    }

    [Fact]
    public void Install_twice_gives_the_same_settings()
    {
        var once = Settings(UserSettings);
        HookSettings.Install(once, Agent.Claude, Command);
        var twice = once.DeepClone().AsObject();
        HookSettings.Install(twice, Agent.Claude, Command);

        Assert.Equal(once.ToJsonString(), twice.ToJsonString());
    }

    [Fact]
    public void Uninstall_restores_the_user_settings()
    {
        var settings = Settings(UserSettings);
        HookSettings.Install(settings, Agent.Claude, Command);

        HookSettings.Uninstall(settings, Command);

        Assert.Equal(Settings(UserSettings).ToJsonString(), settings.ToJsonString());
    }

    [Fact]
    public void Codex_hooks_have_no_matcher_so_they_match_every_tool()
    {
        var settings = Settings("{}");
        HookSettings.Install(settings, Agent.Codex, Command);

        var group = settings["hooks"]!["PostToolUse"]![0]!.AsObject();
        Assert.False(group.ContainsKey("matcher"));
    }

    [Fact]
    public void Hook_command_quotes_only_paths_with_spaces()
    {
        Assert.Equal("C:/tools/sminer.exe hook codex", HookSettings.HookCommand(@"C:\tools\sminer.exe", Agent.Codex));
        Assert.Equal("\"C:/my tools/sminer.exe\" hook claude", HookSettings.HookCommand(@"C:\my tools\sminer.exe", Agent.Claude));
    }
}
