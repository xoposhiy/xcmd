// @implements find-files, find-file-text, prioritize-search, inspect-search-scope, control-search
using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Xcmd.Core.Browsing;

public sealed class FileSearchSession(FileSearchQuery query, IFileSearchSource source, Action<FileSearchResult> found)
{
    private readonly SearchNameMatcher names = new(query);
    private readonly ConcurrentQueue<SearchCandidate> deferred = new();
    private readonly ConcurrentQueue<SearchFailure> failures = new();
    private readonly HashSet<string> emitted = new(StringComparer.OrdinalIgnoreCase);
    private int visited;
    private int resultCount;
    private int running;
    private bool started;
    public int Visited => Volatile.Read(ref visited);
    public int ResultCount => Volatile.Read(ref resultCount);
    public int DeferredCount => deferred.Count;
    public IReadOnlyList<DeferredSearchLocation> DeferredLocations => deferred.Select(candidate =>
        new DeferredSearchLocation(candidate.Entry.FullPath, candidate.Entry.IsDirectory, FileSearchScope.DeferredReason(candidate) ?? "Deferred", candidate.IgnoredBy)).ToArray();
    public IReadOnlyList<SearchFailure> Failures => failures.Concat(source.Failures).ToArray();
    public bool Stopped
    {
        get; private set;
    }
    public bool Limited
    {
        get; private set;
    }
    public bool IsRunning => Volatile.Read(ref running) != 0;

    public async Task RunAsync(bool includeDeferred, CancellationToken token)
    {
        if (Interlocked.Exchange(ref running, 1) != 0)
            throw new InvalidOperationException("This search is already running.");
        try
        {
            query.Validate();
            var start = new SearchStart();
            if (!started)
                await AddRootAsync(start, token).ConfigureAwait(false);
            if (includeDeferred)
                AddDeferred(start);
            await SearchAsync(start, includeDeferred, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { Stopped = true; }
        finally { Volatile.Write(ref running, 0); }
    }

    // The directories to traverse and the files to search when a run starts.
    private sealed class SearchStart
    {
        public Queue<string> Directories { get; } = new();
        public List<SearchCandidate> Files { get; } = [];
    }

    private async Task AddRootAsync(SearchStart start, CancellationToken token)
    {
        if (query.RootIsFile)
        {
            start.Files.Add(await source.ReadFileAsync(query.Root, token).ConfigureAwait(false));
            Interlocked.Increment(ref visited);
        }
        else
            start.Directories.Enqueue(query.Root);
        started = true;
    }

    private void AddDeferred(SearchStart start)
    {
        while (deferred.TryDequeue(out var candidate))
        {
            if (candidate.Entry.IsDirectory)
            {
                EmitName(candidate.Entry);
                start.Directories.Enqueue(candidate.Entry.FullPath);
            }
            else
                start.Files.Add(candidate);
        }
    }

    // Text search reads small files on two workers, large files on one worker and files inside archives on one worker.
    // One more worker traverses the archives that the main traversal finds.
    private async Task SearchAsync(SearchStart start, bool includeDeferred, CancellationToken token)
    {
        var channels = new SearchChannels();
        var workers = new[]
        {
            ConsumeAsync(channels.Small.Reader, token), ConsumeAsync(channels.Small.Reader, token),
            ConsumeAsync(channels.Large.Reader, token), ConsumeAsync(channels.ArchiveText.Reader, token)
        };
        var archiveWorker = ReadArchivesAsync(channels.Archives.Reader, channels.ArchiveText.Writer, includeDeferred, token);
        try
        {
            var lanes = channels.Lanes;
            foreach (var candidate in start.Files)
                Schedule(candidate, lanes);
            await TraverseAsync(start.Directories, lanes, includeDeferred, token).ConfigureAwait(false);
        }
        finally
        {
            channels.Archives.Writer.TryComplete();
            try
            {
                await archiveWorker.ConfigureAwait(false);
            }
            finally
            {
                channels.CompleteText();
                await Task.WhenAll(workers).ConfigureAwait(false);
            }
        }
    }

    private sealed class SearchChannels
    {
        public Channel<FileEntry> Small { get; } = TextChannel();
        public Channel<FileEntry> Large { get; } = TextChannel();
        public Channel<FileEntry> ArchiveText { get; } = TextChannel();
        public Channel<string> Archives
        {
            get;
        } = Channel.CreateUnbounded<string>(new()
        {
            SingleReader = true,
            SingleWriter = true
        });
        public SearchLanes Lanes => new(Small.Writer, Large.Writer, Archives.Writer);

        public void CompleteText()
        {
            Small.Writer.TryComplete();
            Large.Writer.TryComplete();
            ArchiveText.Writer.TryComplete();
        }

        private static Channel<FileEntry> TextChannel() => Channel.CreateUnbounded<FileEntry>(new()
        {
            SingleWriter = false
        });
    }

    // Where a found file goes: the text search for small or large files, or the archive traversal.
    // Archives is null inside an archive, because nested archives are not searched.
    private sealed record SearchLanes(ChannelWriter<FileEntry> Small, ChannelWriter<FileEntry> Large, ChannelWriter<string>? Archives)
    {
        public void WriteText(FileEntry entry) => (entry.Size <= 1024 * 1024 ? Small : Large).TryWrite(entry);
    }

    private async Task TraverseAsync(Queue<string> directories, SearchLanes lanes, bool includeDeferred, CancellationToken token)
    {
        while (directories.TryDequeue(out var directory) && !Limited)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var entries = await source.ReadDirectoryAsync(directory, token).ConfigureAwait(false);
                foreach (var candidate in entries.OrderBy(item => item.Entry.IsDirectory).ThenBy(item => item.Entry.Size))
                {
                    token.ThrowIfCancellationRequested();
                    if (Interlocked.Increment(ref visited) > 200_000)
                    {
                        Limited = true;
                        break;
                    }
                    if (!includeDeferred && FileSearchScope.IsDeferred(candidate))
                        deferred.Enqueue(candidate);
                    else
                        Visit(candidate, directories, lanes);
                }
            }
            catch (Exception error) when (IsSearchError(error)) { Fail(directory, error.Message, FailureReason(directory, error), true); }
        }
    }

    private void Visit(SearchCandidate candidate, Queue<string> directories, SearchLanes lanes)
    {
        var entry = candidate.Entry;
        if (entry.IsLink)
        {
            Fail(entry.FullPath, "Links are not followed.", "Link", entry.IsDirectory);
            return;
        }
        if (entry.IsDirectory)
        {
            EmitName(entry);
            directories.Enqueue(entry.FullPath);
        }
        else
            Schedule(candidate, lanes);
    }

    private void Schedule(SearchCandidate candidate, SearchLanes lanes)
    {
        var entry = candidate.Entry;
        EmitName(entry);
        if (ArchivePath.OpensOnEnter(entry.FullPath))
        {
            if (lanes.Archives != null)
                lanes.Archives.TryWrite(ArchivePath.Root(entry.FullPath));
            else
                Fail(entry.FullPath, "Nested archive contents are not searched.", "Archive");
        }
        else if (query.Text.Length > 0 && names.Matches(entry, Relative(entry.FullPath)))
            lanes.WriteText(entry);
    }

    private async Task ReadArchivesAsync(ChannelReader<string> archives, ChannelWriter<FileEntry> text,
        bool includeDeferred, CancellationToken token)
    {
        var lanes = new SearchLanes(text, text, null);
        await foreach (var root in archives.ReadAllAsync(token).ConfigureAwait(false))
            await TraverseAsync(new Queue<string>([root]), lanes, includeDeferred, token).ConfigureAwait(false);
    }

    private async Task ConsumeAsync(ChannelReader<FileEntry> entries, CancellationToken token)
    {
        await foreach (var entry in entries.ReadAllAsync(token).ConfigureAwait(false))
        {
            if (Limited)
                continue;
            try
            {
                var match = await source.FindTextAsync(entry.FullPath, query, token).ConfigureAwait(false);
                if (match != null)
                    Emit(entry, match);
            }
            catch (Exception error) when (IsSearchError(error)) { Fail(entry.FullPath, error.Message, FailureReason(entry.FullPath, error)); }
        }
    }

    private void EmitName(FileEntry entry)
    {
        if (query.Text.Length == 0 && names.Matches(entry, Relative(entry.FullPath)))
            Emit(entry, null);
    }

    private void Emit(FileEntry entry, SearchTextMatch? match)
    {
        lock (emitted)
        {
            if (resultCount >= 20_000)
            {
                Limited = true;
                return;
            }
            if (!emitted.Add(entry.FullPath))
                return;
            Interlocked.Increment(ref resultCount);
            found(new(entry, Relative(entry.FullPath), match));
        }
    }

    private string Relative(string path) => ArchivePath.Display(Path.GetRelativePath(query.RootIsFile ? ArchivePath.Parent(query.Root)! : query.Root, path));
    private void Fail(string path, string message, string reason, bool directory = false) => failures.Enqueue(new(path, message, reason, directory));
    private static string FailureReason(string path, Exception error) => error switch
    {
        UnauthorizedAccessException => "Access",
        System.Text.RegularExpressions.RegexMatchTimeoutException => "Regex",
        _ => ArchivePath.IsEntry(path) || ArchivePath.OpensOnEnter(path) ? "Archive" : "Read"
    };
    private static bool IsSearchError(Exception error) => error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Text.RegularExpressions.RegexMatchTimeoutException;
}
