// @implements agent-session-file-actions
namespace Xcmd.Core.SessionFileActions;

[Flags]
public enum FileAction { Locate = 1, Read = 2, Edit = 4, Execute = 8 }

public sealed record FileChange(string Path, string Kind, string Destination = "");
public sealed record FileActionCall(int Line, int End, int Block, string Tool, string Directory)
{
    public string Path { get; init; } = "";
    public string Command { get; init; } = "";
    public string Output { get; init; } = "";
    public string Patch { get; init; } = "";
    public bool Succeeded { get; init; } = true;
    public bool Media { get; init; }
    public IReadOnlyList<FileChange> Changes { get; init; } = [];
}

public sealed record FileActionBlock(int Boundary, IReadOnlyDictionary<string, FileAction> Files, IReadOnlyList<string> CreatedThenRead);

public sealed class FileActionSession(string root, string? home = null, string? gitRoot = null)
{
    public IReadOnlyList<FileActionBlock> Analyze(IEnumerable<FileActionCall> calls, CancellationToken token = default)
    {
        var paths = new RecordedPaths(root, home);
        var lifetime = new FileLifetimes(paths);
        var shell = new ShellFileActions(paths, gitRoot);
        foreach (var call in calls.OrderBy(c => c.Line))
        {
            token.ThrowIfCancellationRequested();
            var cwd = paths.Absolute(call.Directory, paths.Root) ?? paths.Root;
            var evidence = new FileEvidence(paths, cwd);
            var kind = call.Tool.ToLowerInvariant();
            if (kind is "bash" or "powershell" or "commandexecution" or "exec_command" or "shell_command" or "grep" or "glob")
                shell.Observe(call, evidence);
            else ObserveTool(call, kind, evidence);
            shell.InvalidateEditedScripts(evidence);
            lifetime.Observe(call, evidence);
        }
        return lifetime.Blocks();
    }

    private static void ObserveTool(FileActionCall call, string kind, FileEvidence evidence)
    {
        if (!call.Succeeded)
        {
            if (kind == "read" && System.Text.RegularExpressions.Regex.IsMatch(call.Output, "does not exist|no such file", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                evidence.Record(call.Path, life: Life.Absent);
            return;
        }
        switch (kind)
        {
            case "filechange":
            case "apply_patch":
                foreach (var change in call.Changes)
                {
                    if (change.Destination.Length > 0) evidence.Move(change.Path, change.Destination);
                    else evidence.Record(change.Path, FileAction.Edit, change.Kind switch { "add" => Life.Create, "delete" => Life.Delete, _ => Life.None });
                }
                break;
            case "read":
            case "view_image":
            case "imageview":
                evidence.Record(call.Path, kind != "read" || call.Media || call.Output.Trim().Length > 0 ? FileAction.Read : FileAction.Locate);
                break;
            case "write":
            case "edit":
            case "multiedit":
            case "notebookedit":
                evidence.Record(call.Path, FileAction.Edit, call.Output.StartsWith("File created successfully", StringComparison.OrdinalIgnoreCase) ? Life.Create : Life.None);
                break;
        }
    }
}

internal enum Life { None, Create, Delete, Move, Directory, EnsureDirectory, Listing, Absent }
internal sealed record Observation(string Path, FileAction Action, Life Life, string? Destination = null);

internal sealed class FileEvidence(RecordedPaths paths, string directory)
{
    internal string Directory { get; } = directory;
    internal List<Observation> Items { get; } = [];
    internal void Record(string value, FileAction action = 0, Life life = Life.None, string? cwd = null)
    {
        var path = paths.File(value, cwd ?? Directory);
        if (path != null) Items.Add(new(path, action, life));
    }

    internal void Move(string source, string destination, string? cwd = null)
    {
        var from = paths.File(source, cwd ?? Directory);
        var to = paths.File(destination, cwd ?? Directory);
        if (from != null && to != null) Items.Add(new(from, FileAction.Edit, Life.Move, to));
    }
}
