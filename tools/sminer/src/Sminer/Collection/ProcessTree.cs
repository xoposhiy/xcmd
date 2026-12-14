// @implements collect-file-action-dataset
namespace Sminer.Collection;

/// <summary>Parent links and image names of processes, filled from a snapshot and from ETW process events.</summary>
public sealed class ProcessTree
{
    private const int MaxDepth = 64;

    /// <summary>Processes between an agent and the hook command. They are not the agent.</summary>
    private static readonly HashSet<string> Launchers = new(StringComparer.OrdinalIgnoreCase)
    {
        "sminer.exe", "bash.exe", "sh.exe", "dash.exe", "env.exe", "cmd.exe", "pwsh.exe",
        "powershell.exe", "conhost.exe", "OpenConsole.exe", "winpty-agent.exe",
    };

    private readonly Dictionary<int, (int Parent, string Image)> processes = [];
    private readonly Lock gate = new();

    public void Add(int processId, int parentId, string image)
    {
        lock (gate)
            processes[processId] = (parentId, Path.GetFileName(image));
    }

    public string? Image(int processId)
    {
        lock (gate)
            return processes.TryGetValue(processId, out var process) ? process.Image : null;
    }

    /// <summary>The nearest ancestor of the hook process that is not a shell or console host.</summary>
    public int? AgentOf(int hookProcessId)
    {
        lock (gate)
        {
            var current = hookProcessId;
            for (var depth = 0; depth < MaxDepth && processes.TryGetValue(current, out var process); depth++)
            {
                if (current != hookProcessId && !Launchers.Contains(process.Image))
                    return current;
                if (process.Parent == current || process.Parent == 0)
                    return null;
                current = process.Parent;
            }
            return null;
        }
    }

    /// <summary>The first of <paramref name="roots"/> that is the process or one of its ancestors.</summary>
    public int? RootOf(int processId, IReadOnlySet<int> roots)
    {
        lock (gate)
        {
            var current = processId;
            for (var depth = 0; depth < MaxDepth; depth++)
            {
                if (roots.Contains(current))
                    return current;
                if (!processes.TryGetValue(current, out var process) || process.Parent == current || process.Parent == 0)
                    return null;
                current = process.Parent;
            }
            return null;
        }
    }
}
