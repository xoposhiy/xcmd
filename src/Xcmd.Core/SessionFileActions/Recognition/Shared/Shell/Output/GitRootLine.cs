// @implements agent-session-file-actions
namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

// The repository root printed by `git rev-parse --show-toplevel`.
internal static class GitRootLine
{
    internal static bool IsProbe(ShellCommand command) =>
        command.Is("git") && command.Args.TakeLast(2).SequenceEqual(["rev-parse", "--show-toplevel"]);

    internal static string? Find(List<ShellCommand> commands, string output)
    {
        if (!commands.Any(IsProbe)) return null;
        var lines = output.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0);
        if (IsProbe(commands[0])) return lines.FirstOrDefault() is { } first && IsAbsolute(first) ? first : null;
        return lines.Where(IsAbsolute).Take(2).ToArray() is [var line] ? line : null;

        static bool IsAbsolute(string line) => RecordedPaths.IsAbsolute(line.Replace('\\', '/'));
    }
}
