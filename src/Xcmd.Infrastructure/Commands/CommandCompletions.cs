// @implements complete-command, external-launch

using Xcmd.Core.Commands;

namespace Xcmd.Infrastructure.Commands;

public static class CommandCompletions
{
    public static Task<CommandSuggestion[]> FindAsync(CommandToken token, string directory, CancellationToken cancellationToken) =>
        Task.Run(() => Find(token, directory, cancellationToken), cancellationToken);

    private static CommandSuggestion[] Find(CommandToken token, string directory, CancellationToken cancellationToken)
    {
        var prefix = token.Prefix;
        var matches = prefix.StartsWith('%') && prefix.IndexOf('%', 1) < 0
            ? EnvironmentNames(prefix[1..])
            : FileNames(token, directory, cancellationToken);
        return matches.DistinctBy(item => item.Value, StringComparer.OrdinalIgnoreCase)
            .OrderBy(item => item.Value, StringComparer.OrdinalIgnoreCase)
            .Take(100).ToArray();
    }

    private static IEnumerable<CommandSuggestion> EnvironmentNames(string prefix) =>
        Environment.GetEnvironmentVariables().Keys.Cast<string>()
            .Where(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(name => new CommandSuggestion("%" + name + "%"));

    private static IEnumerable<CommandSuggestion> FileNames(CommandToken token, string directory, CancellationToken cancellationToken)
    {
        var start = token.Prefix.LastIndexOfAny(['\\', '/']) + 1;
        var parent = token.Prefix[..start];
        var path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(parent.Length == 0 ? "." : parent), directory);
        var search = new FileSearch(token.Prefix[start..], cancellationToken);
        search.AddFiles(path, parent);
        if (token.Program && parent.Length == 0)
            search.AddProgramsFromPath();
        return search.Matches;
    }

    private sealed class FileSearch(string leaf, CancellationToken cancellationToken)
    {
        private const int CandidateLimit = 300;
        private static readonly string[] ProgramExtensions = [".exe", ".com", ".cmd", ".bat"];
        public List<CommandSuggestion> Matches { get; } = [];

        public void AddProgramsFromPath()
        {
            foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var path = folder.Trim('"');
                if (Path.IsPathFullyQualified(path))
                    AddFiles(path, "", programsOnly: true);
                if (Matches.Count >= CandidateLimit)
                    break;
            }
        }

        public void AddFiles(string path, string prefix, bool programsOnly = false)
        {
            try
            {
                foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (Match(entry, prefix, programsOnly) is not { } match)
                        continue;
                    Matches.Add(match);
                    if (Matches.Count >= CandidateLimit)
                        break;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
        }

        private CommandSuggestion? Match(FileSystemInfo entry, string prefix, bool programsOnly)
        {
            if (!entry.Name.StartsWith(leaf, StringComparison.OrdinalIgnoreCase))
                return null;
            var folder = entry.Attributes.HasFlag(FileAttributes.Directory);
            if (programsOnly && (folder || !ProgramExtensions.Contains(entry.Extension, StringComparer.OrdinalIgnoreCase)))
                return null;
            return new(prefix + entry.Name + (folder ? "\\" : ""), folder);
        }
    }
}
