// @implements agent-session-file-actions
namespace Xcmd.Core.SessionFileActions.Model;

public enum FileAction
{
    ReadFull, ReadPart, WriteFull, WritePart
}
public enum ToolStatus
{
    Succeeded, Failed, Running
}
// Cmd is the Windows command interpreter cmd.exe.
public enum ShellKind
{
    Bash, PowerShell, Cmd
}
public enum FileChangeKind
{
    Add, Update, Delete, Move
}

public sealed record RecognizedFile(string Path, FileAction? Action = null);
public sealed record FileChange(string Path, FileChangeKind Kind, string? Destination = null);
public sealed record ToolResult(string? Output = null, ToolStatus? Status = null, bool Truncated = false,
    bool HasMedia = false, IReadOnlyList<FileChange>? ConfirmedChanges = null);
public abstract record ToolInput;
public sealed record ShellInput(string Command, ShellKind? Shell = null, int? OutputLimit = null) : ToolInput;
public sealed record NativeInput(string Path, int? Offset = null, int? Limit = null, string? Mode = null) : ToolInput;
public sealed record FileChangesInput(IReadOnlyList<FileChange> Changes) : ToolInput;
public sealed record ToolCall(string Tool, string? WorkingDirectory, ToolInput Input, ToolResult? Result = null)
{
    // The tool name in lower case without a namespace prefix such as `functions.`.
    internal string ShortToolName => Tool.Split('.')[^1].ToLowerInvariant();
}
