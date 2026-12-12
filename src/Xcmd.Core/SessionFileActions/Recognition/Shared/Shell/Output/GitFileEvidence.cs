// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal sealed class GitFileEvidence
{
    private readonly RecordedPaths paths;
    private readonly List<(string Directory, string Root)> roots = [];
    private readonly ShellCommand[] patches;
    private static readonly Regex AccessWarning = new(@"^warning: unable to access '([^']+)':");

    internal GitFileEvidence(RecordedPaths paths, List<ShellCommand> commands, string output)
    {
        this.paths = paths;
        patches = commands.Where(IsPatchCommand).ToArray();
        if (RootLine(commands, output) is not { } path || paths.Absolute(path, "") is not { } root) return;
        foreach (var probe in commands.Where(IsRootProbe))
        {
            var directory = Directory(probe);
            if (Within(directory, root)) roots.Add((directory, root));
        }
    }

    internal static string? RootLine(List<ShellCommand> commands, string output)
    {
        if (!commands.Any(IsRootProbe)) return null;
        var lines = output.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0);
        if (IsRootProbe(commands[0])) return lines.FirstOrDefault() is { } first && IsAbsolute(first) ? first : null;
        return lines.Where(IsAbsolute).Take(2).ToArray() is [var line] ? line : null;

        static bool IsAbsolute(string line) => RecordedPaths.IsAbsolute(line.Replace('\\', '/'));
    }

    private static bool IsRootProbe(ShellCommand command) =>
        command.Is("git") && command.Args.TakeLast(2).SequenceEqual(["rev-parse", "--show-toplevel"]);

    internal static bool IsPatchCommand(ShellCommand command) =>
        command.Is("git") && (command.Args.Contains("diff") ||
            command.Args.Contains("show") && !command.Args.Any(arg => arg.Contains(':')) ||
            command.Args.Contains("log") && command.Args.TakeWhile(arg => arg != "--").Any(arg => arg is "-p" or "--patch"));

    internal static string? AccessWarningPath(string line)
    {
        var path = AccessWarning.Match(line).Groups[1].Value;
        return RecordedPaths.IsAbsolute(path.Replace('\\', '/')) ? path : null;
    }

    private bool Within(string directory, string root)
    {
        var prefix = root.TrimEnd('/') + "/";
        return paths.Comparer.Equals(directory, root) ||
            directory.Length >= prefix.Length && paths.Comparer.Equals(directory[..prefix.Length], prefix);
    }

    internal string Directory(ShellCommand git)
    {
        var cwd = git.Directory;
        for (var i = 0; i < git.Args.Length - 1; i++)
            if (git.Args[i] == "-C") cwd = paths.Absolute(git.Args[++i], cwd) ?? "";
        return cwd;
    }

    private string? HeaderBase(ShellCommand git)
    {
        var cwd = Directory(git);
        if (git.Args.Any(arg => arg == "--relative" || arg.StartsWith("--relative="))) return cwd;
        return roots.Where(item => Within(cwd, item.Root)).Select(item => item.Root).MaxBy(root => root.Length);
    }

    internal ShellCommand Listing(ShellCommand git) => git with
    {
        Directory = (git.Args.Contains("--full-name") ? HeaderBase(git) : Directory(git)) ?? ""
    };

    internal void ObserveArguments(ShellCommand git, ShellResult result, FileActionEvidence evidence)
    {
        var action = Array.FindIndex(git.Args, arg => arg == "show");
        if (action < 0) return;
        foreach (var operand in git.Args.Skip(action + 1))
        {
            var colon = operand.IndexOf(':');
            if (colon < 0 || colon == operand.Length - 1) continue;
            var file = operand[(colon + 1)..];
            var directory = file.StartsWith("./") || file.StartsWith("../") ? Directory(git) : HeaderBase(git);
            if (directory != null)
                evidence.Record(file, result.Read(git, file, wholeFile: true), directory);
        }
    }

    internal bool Inspect(string line, ShellCommand git, ShellCommand? statusCommand, Action<string, FileAction?, string?> add)
    {
        var header = Regex.Match(line, """^(?:--- a/|\+\+\+ b/)(.+)$""");
        if (header.Success)
        {
            var file = header.Groups[1].Value.Split('\t')[0];
            var targets = patches.SelectMany(command => HeaderPaths(command, file))
                .DistinctBy(RecordedPaths.Key).Take(2).ToArray();
            if (targets is [var path]) add(path, FileAction.ReadPart, null);
            return true;
        }
        var status = Regex.Match(line, @"^(?:[MADRCUT ][MADRCUT ]|\?\?|!!) (.+)$");
        if (statusCommand != null && status.Success && line[..2].Trim().Length > 0)
        {
            var directory = statusCommand.Args.Any(a => a.StartsWith("--porcelain")) ? HeaderBase(statusCommand) : Directory(statusCommand);
            if (directory != null)
                foreach (var file in status.Groups[1].Value.Split(" -> ").Where(s => !s.EndsWith('/')))
                    add(file, null, directory);
            return true;
        }
        var message = Regex.Match(line, @"in the working copy of '([^']+)'|^\s*(?:create|delete) mode \d+ (.+)$");
        if (!message.Success) return false;
        if (HeaderBase(git) is { } root)
            add(message.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value, null, root);
        return true;
    }

    private IEnumerable<string> HeaderPaths(ShellCommand git, string file)
    {
        if (HeaderBase(git) is { } root)
        {
            if (paths.Absolute(file, root) is { } absolute) yield return absolute;
            yield break;
        }
        var cwd = Directory(git);
        var separator = Array.IndexOf(git.Args, "--");
        var diff = Array.IndexOf(git.Args, "diff");
        var start = Math.Max(diff, separator);
        if (start < 0) yield break;
        foreach (var operand in git.Args.Skip(start + 1).Where(value => !value.StartsWith('-') && !value.StartsWith(':')))
            if (PathspecMatch(operand, file, cwd) is { } path) yield return path;
    }

    private string? PathspecMatch(string operand, string file, string cwd)
    {
        if (paths.Absolute(operand, cwd) is not { } target) return null;
        if (PathEndsWith(target, file)) return target;
        if (!operand.EndsWith('/') && !operand.EndsWith('\\')) return null;

        // A directory pathspec can anchor the matching prefix of a repository-relative header.
        var normalized = file.Replace('\\', '/');
        string? match = null;
        for (var slash = normalized.IndexOf('/'); slash >= 0; slash = normalized.IndexOf('/', slash + 1))
            if (PathEndsWith(target, normalized[..slash]))
            {
                if (match != null) return null;
                match = paths.Absolute(normalized[(slash + 1)..], target);
            }
        return match;
    }

    private static bool PathEndsWith(string absolute, string file) =>
        absolute.EndsWith("/" + file.Replace('\\', '/'),
            RecordedPaths.IsWindows(absolute) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
