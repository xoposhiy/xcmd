// @implements collect-file-action-dataset
using Sminer.Hooks;

namespace Sminer.Dataset;

/// <summary>Where the agents keep their transcripts and their own files.</summary>
public sealed record AgentHomes(string UserHome, string ClaudeProjects, string CodexHome)
{
    public static AgentHomes Current()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new AgentHomes(
            home,
            Path.Combine(home, ".claude", "projects"),
            Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(home, ".codex"));
    }

    /// <summary>
    /// Folders where an agent harness writes its own files, such as the output
    /// files of Claude background commands. Accesses to these files are not
    /// actions of the call.
    /// </summary>
    public IReadOnlyList<string> HarnessDirectories
    {
        get; init;
    } =
        [Path.Combine(Path.GetTempPath(), "claude") + Path.DirectorySeparatorChar];

    public bool IsHarnessFile(string path) =>
        HarnessDirectories.Any(directory => path.StartsWith(directory, StringComparison.OrdinalIgnoreCase));

    /// <summary>The transcript files that can hold the calls of a session, including Claude subagent files.</summary>
    public IReadOnlyList<string> TranscriptFiles(Agent agent, string? transcriptPath, string sessionId)
    {
        var files = new List<string>();
        if (transcriptPath is not null && File.Exists(transcriptPath))
            files.Add(Path.GetFullPath(transcriptPath));
        else if (agent == Agent.Codex && FindCodexRollout(sessionId) is { } rollout)
            files.Add(rollout);

        if (agent == Agent.Claude && files.Count == 1)
        {
            var subagents = Path.Combine(Path.ChangeExtension(files[0], null), "subagents");
            if (Directory.Exists(subagents))
                files.AddRange(Directory.GetFiles(subagents, "*.jsonl"));
        }
        return files;
    }

    private string? FindCodexRollout(string sessionId)
    {
        foreach (var folder in new[] { "sessions", "archived_sessions" })
        {
            var root = Path.Combine(CodexHome, folder);
            if (!Directory.Exists(root))
                continue;
            var match = Directory.EnumerateFiles(root, $"*{sessionId}.jsonl", SearchOption.AllDirectories).FirstOrDefault();
            if (match is not null)
                return match;
        }
        return null;
    }
}
