// @implements collect-file-action-dataset, benchmark-file-action-recognition
using System.Diagnostics;
using System.Text;

namespace Sminer.Dataset;

/// <summary>How git sees a file. The review uses it to score only the files that a repository keeps.</summary>
public enum GitState
{
    /// <summary>The index of the repository has the file.</summary>
    Tracked,

    /// <summary>The file is in a repository, not in its index, and not ignored, for example a new source file.</summary>
    Untracked,

    /// <summary>An ignore rule of the repository matches the file, for example a build output or a log.</summary>
    Ignored,

    /// <summary>No repository contains the file.</summary>
    Outside,
}

/// <summary>Finds the git state of files with two git commands for each repository.</summary>
public static class GitStatus
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public static string Name(this GitState state) => state.ToString().ToLowerInvariant();

    /// <summary>The state of each path. A path is missing from the result when git fails for its repository.</summary>
    public static Dictionary<string, GitState> Classify(IEnumerable<string> paths)
    {
        var result = new Dictionary<string, GitState>(StringComparer.OrdinalIgnoreCase);
        var repositories = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in paths.Distinct(StringComparer.OrdinalIgnoreCase).GroupBy(path => Repository(path, repositories)))
        {
            if (group.Key is not { } root)
            {
                foreach (var path in group)
                    result[path] = GitState.Outside;
                continue;
            }
            ClassifyRepository(root, group, result);
        }
        return result;
    }

    private static void ClassifyRepository(string root, IEnumerable<string> paths, Dictionary<string, GitState> result)
    {
        var relative = paths.ToLookup(path => Path.GetRelativePath(root, path).Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
        var names = relative.Select(paths => paths.Key).ToArray();
        if (Tracked(root, names) is not { } tracked)
            return;
        var untracked = names.Except(tracked, StringComparer.OrdinalIgnoreCase).ToList();
        var ignored = untracked.Count == 0 ? [] : Git(root, ["check-ignore", "-z", "--stdin"], untracked);
        if (ignored is null)
            return;
        foreach (var aliases in relative)
        {
            var name = aliases.Key;
            var state = tracked.Contains(name) ? GitState.Tracked : ignored.Contains(name) ? GitState.Ignored : GitState.Untracked;
            foreach (var path in aliases)
                result[path] = state;
        }
    }

    /// <summary>The names that the index has. ls-files takes names only as arguments, so long lists go in parts.</summary>
    private static HashSet<string>? Tracked(string root, string[] names)
    {
        var tracked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in names.Chunk(100))
        {
            if (Git(root, ["--literal-pathspecs", "ls-files", "-z", "--", .. part], []) is not { } found)
                return null;
            tracked.UnionWith(found);
        }
        return tracked;
    }

    /// <summary>The working tree root above the path: the nearest directory with a <c>.git</c> folder or file.</summary>
    private static string? Repository(string path, Dictionary<string, string?> known)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        var visited = new List<string>();
        string? root = null;
        for (; directory != null; directory = Path.GetDirectoryName(directory))
        {
            if (known.TryGetValue(directory, out root))
                break;
            visited.Add(directory);
            var marker = Path.Combine(directory, ".git");
            if (Directory.Exists(marker) || File.Exists(marker))
            {
                root = directory;
                break;
            }
        }
        foreach (var item in visited)
            known[item] = root;
        return root;
    }

    /// <summary>Runs git with the names on standard input and returns the names that git prints, or null when git fails.</summary>
    private static HashSet<string>? Git(string root, string[] arguments, IEnumerable<string> names)
    {
        var start = new ProcessStartInfo("git")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(false),
        };
        // The collector runs as administrator, and git refuses repositories of another owner without safe.directory.
        foreach (var argument in (string[])["-c", "safe.directory=*", "-c", "core.quotepath=off", "-C", root, .. arguments])
            start.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            foreach (var name in names)
                process.StandardInput.Write(name + "\0");
            process.StandardInput.Close();
            if (!process.WaitForExit(Timeout))
            {
                process.Kill();
                return null;
            }
            // check-ignore exits with 1 when no name is ignored.
            if (process.ExitCode is not (0 or 1))
                return null;
            return new HashSet<string>(output.Result.Split('\0', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return null;
        }
    }
}
