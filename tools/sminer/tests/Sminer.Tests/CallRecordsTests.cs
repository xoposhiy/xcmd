// @tests collect-file-action-dataset
using Sminer.Dataset;
using Sminer.Labeling;
using Sminer.Tests.Infrastructure;
using static Sminer.Tests.Infrastructure.Calls;

namespace Sminer.Tests;

public class CallRecordsTests
{
    [Fact]
    public void Stored_candidates_come_back_with_accesses_and_snapshots()
    {
        using var directory = new TemporaryDirectory();
        var store = new DatasetStore(directory.Root, AgentHomes.Current());
        var accesses = AccessKind.Open | AccessKind.Read | AccessKind.ReadBeforeWrite | AccessKind.Replace | AccessKind.Write;
        Candidate[] candidates = [new(InRepo("README.md"), accesses, Mentioned: true, ReadmeText), new(InRepo("app.exe"), AccessKind.Open, Mentioned: true, null)];

        var stored = CallRecords.Candidates(candidates, store.SaveSnapshot);
        var restored = CallRecords.ReadCandidates(stored, store.LoadSnapshot);

        Assert.Equal(candidates, restored);
    }

    [Fact]
    public void Same_content_is_stored_once()
    {
        using var directory = new TemporaryDirectory();
        var store = new DatasetStore(directory.Root, AgentHomes.Current());

        Assert.Equal(store.SaveSnapshot(ReadmeText), store.SaveSnapshot(ReadmeText));
        Assert.Single(Directory.EnumerateFiles(store.SnapshotsDirectory, "*", SearchOption.AllDirectories));
    }
}
