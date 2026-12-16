// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Output;

// Files that Git commands name: `git show rev:file`, patch headers, status lines and change messages.
internal sealed class GitFileActions
{
    private readonly RecordedPaths paths;
    private readonly List<(string Directory, string Root)> roots = [];
    private readonly ShellCommand[] patches;
    private static readonly Regex AccessWarning = new(@"^warning: unable to access '([^']+)':");

    public GitFileActions(RecordedPaths paths, List<ShellCommand> commands, string output)
    {
        this.paths = paths;
        patches = commands.Where(IsPatchCommand).ToArray();
        if (GitRootLine.Find(commands, output) is not { } path || paths.Resolve(path, "") is not { } root)
            return;
        foreach (var probe in commands.Where(GitRootLine.IsRootQuery))
        {
            var directory = WorkingDirectory(probe);
            if (Within(directory, root))
                roots.Add((directory, root));
        }
    }

    public static bool IsPatchCommand(ShellCommand command) =>
        command.Is("git") && (command.Args.Contains("diff") ||
            command.Args.Contains("show") && !command.Args.Any(arg => arg.Contains(':')) ||
            command.Args.Contains("log") && command.Args.TakeWhile(arg => arg != "--").Any(arg => arg is "-p" or "--patch"));

    public static string? FindAccessWarningPath(string line)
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

    // The directory that `git -C dir` selects, or the command directory.
    public string WorkingDirectory(ShellCommand git)
    {
        var cwd = git.Directory;
        for (var i = 0; i < git.Args.Length - 1; i++)
            if (git.Args[i] == "-C")
                cwd = paths.Resolve(git.Args[++i], cwd) ?? "";
        return cwd;
    }

    // The directory that repository-relative paths in the output start from, or null when the call does not show the repository root.
    private string? HeaderBase(ShellCommand git)
    {
        var cwd = WorkingDirectory(git);
        if (git.Args.Any(arg => arg == "--relative" || arg.StartsWith("--relative=")))
            return cwd;
        return roots.Where(item => Within(cwd, item.Root)).Select(item => item.Root).MaxBy(root => root.Length);
    }

    public ShellCommand WithListingDirectory(ShellCommand git) => git with
    {
        Directory = (git.Args.Contains("--full-name") ? HeaderBase(git) : WorkingDirectory(git)) ?? ""
    };

    public List<RecognizedFile> RecognizeShowArguments(ShellCommand git, ShellResult result)
    {
        var files = new List<RecognizedFile>();
        var action = Array.FindIndex(git.Args, arg => arg == "show");
        if (action < 0)
            return files;
        foreach (var operand in git.Args.Skip(action + 1))
        {
            var colon = operand.IndexOf(':');
            if (colon < 0 || colon == operand.Length - 1)
                continue;
            var file = operand[(colon + 1)..];
            var directory = file.StartsWith("./") || file.StartsWith("../") ? WorkingDirectory(git) : HeaderBase(git);
            if (directory != null && paths.ToRecognizedFile(file, result.ClassifyRead(git, file, wholeFile: true), directory) is { } found)
                files.Add(found);
        }
        return files;
    }

    // Returns false when the line is not a Git patch header, status line or change message.
    public bool TryRecognizeLine(string line, ShellCommand git, ShellCommand? statusCommand, out List<RecognizedFile> files)
    {
        var found = files = [];
        return TryRecognizePatchHeader(line, found) ||
            TryRecognizeStatusLine(line, statusCommand, found) ||
            TryRecognizeChangeMessage(line, git, found);
    }

    private bool TryRecognizePatchHeader(string line, List<RecognizedFile> found)
    {
        var header = Regex.Match(line, """^(?:--- a/|\+\+\+ b/)(.+)$""");
        if (!header.Success)
            return false;
        var file = header.Groups[1].Value.Split('\t')[0];
        var targets = patches.SelectMany(command => HeaderPaths(command, file))
            .DistinctBy(RecordedPaths.ComparisonKey).Take(2).ToArray();
        if (targets is [var path])
            Record(found, path, FileAction.ReadPart, null);
        return true;
    }

    private bool TryRecognizeStatusLine(string line, ShellCommand? statusCommand, List<RecognizedFile> found)
    {
        var status = Regex.Match(line, @"^(?:[MADRCUT ][MADRCUT ]|\?\?|!!) (.+)$");
        if (statusCommand == null || !status.Success || line[..2].Trim().Length == 0)
            return false;
        var directory = statusCommand.Args.Any(a => a.StartsWith("--porcelain")) ? HeaderBase(statusCommand) : WorkingDirectory(statusCommand);
        if (directory != null)
            foreach (var file in status.Groups[1].Value.Split(" -> ").Where(s => !s.EndsWith('/')))
                Record(found, file, null, directory);
        return true;
    }

    private bool TryRecognizeChangeMessage(string line, ShellCommand git, List<RecognizedFile> found)
    {
        var message = Regex.Match(line, @"in the working copy of '([^']+)'|^\s*(?:create|delete) mode \d+ (.+)$");
        if (!message.Success)
            return false;
        if (HeaderBase(git) is { } root)
            Record(found, message.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value, null, root);
        return true;
    }

    private void Record(List<RecognizedFile> found, string path, FileAction? action, string? directory)
    {
        if (paths.ToRecognizedFile(path.Trim(), action, directory) is { } file)
            found.Add(file);
    }

    private IEnumerable<string> HeaderPaths(ShellCommand git, string file)
    {
        if (HeaderBase(git) is { } root)
        {
            if (paths.Resolve(file, root) is { } absolute)
                yield return absolute;
            yield break;
        }
        var cwd = WorkingDirectory(git);
        var separator = Array.IndexOf(git.Args, "--");
        var diff = Array.IndexOf(git.Args, "diff");
        var start = Math.Max(diff, separator);
        if (start < 0)
            yield break;
        foreach (var operand in git.Args.Skip(start + 1).Where(value => !value.StartsWith('-') && !value.StartsWith(':')))
            if (MatchPathspec(operand, file, cwd) is { } path)
                yield return path;
    }

    private string? MatchPathspec(string operand, string file, string cwd)
    {
        if (paths.Resolve(operand, cwd) is not { } target)
            return null;
        if (PathEndsWith(target, file))
            return target;
        if (!operand.EndsWith('/') && !operand.EndsWith('\\'))
            return null;

        // A directory pathspec can anchor the matching prefix of a repository-relative header.
        var normalized = file.Replace('\\', '/');
        string? match = null;
        for (var slash = normalized.IndexOf('/'); slash >= 0; slash = normalized.IndexOf('/', slash + 1))
            if (PathEndsWith(target, normalized[..slash]))
            {
                if (match != null)
                    return null;
                match = paths.Resolve(normalized[(slash + 1)..], target);
            }
        return match;
    }

    private static bool PathEndsWith(string absolute, string file) =>
        absolute.EndsWith("/" + file.Replace('\\', '/'),
            RecordedPaths.IsWindows(absolute) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
