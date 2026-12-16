// @implements repository-status, inspect-ci-status
using System.ComponentModel;
using System.Diagnostics;
using Xcmd.Core.Repository;

namespace Xcmd.Infrastructure.Git;

public interface IGitStatusReader
{
    Task<string?> FindRootAsync(string directory, CancellationToken cancellationToken);
    Task<GitStatus?> ReadAsync(string directory, CancellationToken cancellationToken);
    Task<GitStatus[]> ReadChildRepositoriesAsync(string directory, CancellationToken cancellationToken);
}

public sealed record GitStatus(string Branch, int Staged, int Changed, int Untracked, int Conflicts, int Ahead, int Behind)
{
    public int Deleted
    {
        get; init;
    }
    public bool HasRemote
    {
        get; init;
    }
    public WorkflowTarget? WorkflowTarget
    {
        get; init;
    }
    public string? Upstream
    {
        get; init;
    }
    public string? Root
    {
        get; init;
    }
    public GitBranchTip[] RecentBranches { get; init; } = [];
    public GitPathStatus[] Paths { get; init; } = [];
    public string[] IgnoredPaths { get; init; } = [];
    public string[] TrackedIgnoredPaths { get; init; } = [];
}

public sealed class GitStatusReader : IGitStatusReader
{
    public Task<string?> FindRootAsync(string directory, CancellationToken cancellationToken) =>
        Task.Run(() => WorkTreeRoot(directory, cancellationToken), cancellationToken);

    public Task<GitStatus[]> ReadChildRepositoriesAsync(string directory, CancellationToken cancellationToken) =>
        Task.Run(async () =>
        {
            var repositories = new System.Collections.Concurrent.ConcurrentBag<GitStatus>();
            try
            {
                var children = Directory.EnumerateDirectories(directory, "*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 })
                    .Where(path => Path.Exists(Path.Combine(path, ".git")));
                await Parallel.ForEachAsync(children, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken }, async (path, token) =>
                {
                    if (await ReadBackgroundAsync(path, token).ConfigureAwait(false) is { } status)
                        repositories.Add(status);
                }).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException) { }
            return repositories.ToArray();
        }, cancellationToken);

    public Task<GitStatus?> ReadAsync(string directory, CancellationToken cancellationToken) =>
        Task.Run(() => ReadBackgroundAsync(directory, cancellationToken, includeBranches: true), cancellationToken);

    private static async Task<GitStatus?> ReadBackgroundAsync(string directory, CancellationToken cancellationToken, bool includeBranches = false)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var root = WorkTreeRoot(directory, timeout.Token);
            return root == null ? null : await ReadRepositoryAsync(root, includeBranches, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException or OperationCanceledException)
        {
            return null;
        }
    }

    private static async Task<GitStatus?> ReadRepositoryAsync(string root, bool includeBranches, CancellationToken token)
    {
        var output = await RunAsync(root, ["status", "--porcelain=v2", "--branch", "-z", "--untracked-files=normal", "--ignored=matching"], token).ConfigureAwait(false);
        if (output == null)
            return null;
        var remotes = await RunAsync(root, ["remote", "-v"], token).ConfigureAwait(false);
        var records = output.Split('\0');
        var status = new StatusParser().Parse(records, out var detached);
        var workflow = await GitHubWorkflows.TargetAsync(new WorkflowTargetRequest
        {
            Remotes = remotes ?? "",
            Branch = status.Branch,
            Upstream = status.Upstream,
            DetachedCommit = detached,
            ReadTrackingCommit = trackingRef => RunAsync(root, ["rev-parse", "--verify", "--quiet", trackingRef], token)
        }).ConfigureAwait(false);
        var paths = GitStatusPaths.Parse(records);
        var trackedIgnored = await RunAsync(root, ["ls-files", "--cached", "--ignored", "--exclude-standard", "-z"], token).ConfigureAwait(false);
        return status with
        {
            HasRemote = !string.IsNullOrWhiteSpace(remotes),
            Root = root,
            RecentBranches = includeBranches ? await GitBranches.RecentAsync(root, token).ConfigureAwait(false) : [],
            WorkflowTarget = workflow,
            Paths = paths.Changes,
            IgnoredPaths = paths.Ignored,
            TrackedIgnoredPaths = trackedIgnored?.Split('\0', StringSplitOptions.RemoveEmptyEntries) ?? []
        };
    }

    // A process's working directory cannot be deleted on Windows. Running Git in the work tree root
    // instead of the displayed directory lets the user delete or rename that directory during a read.
    internal static string? WorkTreeRoot(string directory, CancellationToken cancellationToken)
    {
        for (var current = new DirectoryInfo(directory); current != null; current = current.Parent)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (current.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                return null;
            if (Path.Exists(Path.Combine(current.FullName, ".git")))
                return current.FullName;
        }
        return null;
    }

    private static async Task<string?> RunAsync(string directory, string[] arguments, CancellationToken cancellationToken)
    {
        using var process = Process.Start(StartInfo(directory, arguments));
        if (process == null)
            return null;
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            await error.ConfigureAwait(false);
            return process.ExitCode == 0 ? await output.ConfigureAwait(false) : null;
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private static ProcessStartInfo StartInfo(string directory, string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add("--no-optional-locks");
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        // The panel location, not an inherited shell environment, selects the repository.
        foreach (var key in start.Environment.Keys.Where(key => key.StartsWith("GIT_", StringComparison.Ordinal)).ToArray())
            start.Environment.Remove(key);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        return start;
    }

    // Reads the branch headers and counts the entries of "git status --porcelain=v2 --branch -z".
    private sealed class StatusParser
    {
        private string branch = "";
        private string oid = "";
        private string? upstream;
        private int staged, changed, untracked, conflicts, ahead, behind, deleted;

        public GitStatus Parse(string[] records, out string? detached)
        {
            for (var i = 0; i < records.Length; i++)
            {
                var line = records[i];
                if (line.StartsWith("# branch.", StringComparison.Ordinal))
                    ReadHeader(line);
                else if (ReadEntry(line))
                    i++; // Rename source is a separate NUL-delimited path.
            }
            detached = branch == "(detached)" ? oid : null;
            if (detached != null)
                branch = "detached " + oid[..Math.Min(8, oid.Length)];
            return new(branch, staged, changed, untracked, conflicts, ahead, behind)
            {
                Deleted = deleted,
                Upstream = upstream
            };
        }

        private void ReadHeader(string line)
        {
            if (line.StartsWith("# branch.head ", StringComparison.Ordinal))
                branch = line[14..];
            else if (line.StartsWith("# branch.oid ", StringComparison.Ordinal))
                oid = line[13..];
            else if (line.StartsWith("# branch.upstream ", StringComparison.Ordinal))
                upstream = line[18..];
            else if (line.StartsWith("# branch.ab ", StringComparison.Ordinal) && line[12..].Split(' ') is [var aheadText, var behindText])
            {
                int.TryParse(aheadText.TrimStart('+'), out ahead);
                int.TryParse(behindText.TrimStart('-'), out behind);
            }
        }

        // Returns true when the next record is the rename source of this entry.
        private bool ReadEntry(string line)
        {
            if (line.StartsWith("? ", StringComparison.Ordinal))
                untracked++;
            else if (line.StartsWith("u ", StringComparison.Ordinal))
                conflicts++;
            else if (line.Length > 4 && (line[0] == '1' || line[0] == '2') && line[1] == ' ')
            {
                var counts = ChangeCounts(line);
                deleted += counts.Deleted;
                staged += counts.Staged;
                changed += counts.Changed;
                return line[0] == '2';
            }
            return false;
        }
    }

    private static (int Deleted, int Staged, int Changed) ChangeCounts(string line) =>
        line[2] == 'D' || line[3] == 'D' ? (1, 0, 0) : (0, line[2] != '.' ? 1 : 0, line[3] != '.' ? 1 : 0);
}
