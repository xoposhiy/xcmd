// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

internal sealed class GitFileEvidence(RecordedPaths paths, string? suppliedRoot)
{
    private readonly HashSet<string> roots = new(paths.Comparer);

    private bool Within(string directory, string root) => paths.Comparer.Equals(directory, root) ||
        directory.Length > root.Length && directory[root.Length] == '/' && paths.Comparer.Equals(directory[..root.Length], root);

    internal string Directory(ShellCommand git)
    {
        var cwd = git.Directory;
        for (var i = 0; i < git.Args.Length - 1; i++)
            if (git.Args[i] == "-C") cwd = paths.Absolute(git.Args[++i], cwd) ?? cwd;
        return cwd;
    }

    internal void Remember(ShellCommand git, string output)
    {
        var path = output.Trim().Replace('\\', '/');
        if (!git.Args.TakeLast(2).SequenceEqual(["rev-parse", "--show-toplevel"]) || path.Contains('\n')) return;
        if ((path.StartsWith('/') || Regex.IsMatch(path, @"^[A-Za-z]:/")) && paths.Absolute(path, git.Directory) is { } root) roots.Add(root);
    }

    private string HeaderBase(ShellCommand git, string file)
    {
        var cwd = Directory(git);
        var known = roots.Where(root => Within(cwd, root)).MaxBy(root => root.Length) ?? suppliedRoot;
        if (git.Args.FirstOrDefault(arg => arg.StartsWith("--relative=")) is { } relative)
            return paths.Absolute(relative[11..], known ?? paths.Root) ?? cwd;
        return paths.GitDirectory(cwd, file, git.Args, known);
    }

    internal ShellCommand Listing(ShellCommand git) => git with
    {
        Directory = git.Args.Contains("--full-name") ? HeaderBase(git, "") : Directory(git)
    };

    internal bool Inspect(string line, ShellCommand git, ShellCommand? statusCommand, Action<string, FileAction, string?> add)
    {
        var header = Regex.Match(line, @"^(?:--- a/|\+\+\+ b/)(.+)$");
        if (header.Success)
        {
            var path = header.Groups[1].Value.Split('\t')[0];
            add(path, FileAction.Read, HeaderBase(git, path));
            return true;
        }
        var status = Regex.Match(line, @"^(?:[MADRCUT ][MADRCUT ]|\?\?|!!) (.+)$");
        if (statusCommand != null && status.Success && line[..2].Trim().Length > 0)
        {
            foreach (var file in status.Groups[1].Value.Split(" -> ").Where(s => !s.EndsWith('/')))
                add(file, FileAction.Locate, statusCommand.Args.Any(a => a.StartsWith("--porcelain")) ? HeaderBase(statusCommand, file) : Directory(statusCommand));
            return true;
        }
        var message = Regex.Match(line, @"in the working copy of '([^']+)'|^\s*(?:create|delete) mode \d+ (.+)$");
        if (!message.Success) return false;
        var name = message.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value;
        add(name, FileAction.Locate, HeaderBase(git, name));
        return true;
    }
}
