// @implements agent-session-file-spending
using System.ComponentModel;
using Xcmd.Core.Sessions;
using Xcmd.Infrastructure.FileSearch;

namespace Xcmd.Infrastructure.SessionInspection;

public static class SessionActivityLocalFiles
{
    public static string? Find(AgentSession session, string recorded)
    {
        try
        {
            var path = Environment.ExpandEnvironmentVariables(recorded);
            if (path.StartsWith("~/", StringComparison.Ordinal))
                path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[2..]);
            if (!Path.IsPathFullyQualified(path))
            {
                if (Path.IsPathRooted(path) || !Path.IsPathFullyQualified(session.ProjectDirectory))
                    return null;
                path = Path.GetFullPath(path, session.ProjectDirectory);
            }
            return File.Exists(path) ? Path.GetFullPath(path) : null;
        }
        catch (ArgumentException) { return null; }
    }

    public static async Task<IReadOnlySet<string>> ReadIgnoredAsync(AgentSession session, SessionActivityReport report, CancellationToken token)
    {
        var directory = session.ProjectDirectory;
        if (!Path.IsPathFullyQualified(directory) || !Directory.Exists(directory))
            return Empty();
        var files = SessionActivityFiles.For(report.Trace, report.Responses).Where(file => !file.External)
            .Select(file => file.Path).ToArray();
        if (files.Length == 0)
            return Empty();
        try
        {
            var paths = files.Select(file => Path.GetFullPath(file, directory)).ToArray();
            var ignored = await new SearchGitScope().IgnoredPathsAsync(directory, paths, token).ConfigureAwait(false);
            return files.Where((_, index) => ignored.Contains(paths[index])).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or Win32Exception)
        {
            return Empty();
        }
    }

    private static HashSet<string> Empty() => new(StringComparer.OrdinalIgnoreCase);
}
