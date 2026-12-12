// @tests collect-file-action-dataset
using Sminer.Collection;
using Sminer.Labeling;
using Sminer.Tests.Infrastructure;

namespace Sminer.Tests;

public class AtomicSavesTests
{
    [Fact]
    public void File_saved_through_a_renamed_temporary_file_is_modified()
    {
        using var directory = new TemporaryDirectory();
        var started = DateTime.Now.AddSeconds(-1);
        var target = directory.File("notes.md", "new text");
        var accesses = new Dictionary<string, AccessKind>(StringComparer.OrdinalIgnoreCase)
        {
            [directory.Path("notes.md.tmp.123")] = AccessKind.Open | AccessKind.Write | AccessKind.Rename,
            [target] = AccessKind.Open | AccessKind.Read,
        };

        AtomicSaves.Mark(accesses, [target], started);

        Assert.True(accesses[target].HasFlag(AccessKind.Modified));
    }

    [Fact]
    public void File_that_changed_without_a_rename_in_its_directory_is_not_modified()
    {
        using var directory = new TemporaryDirectory();
        var started = DateTime.Now.AddSeconds(-1);
        var target = directory.File("collector.log", "written by another program");
        var accesses = new Dictionary<string, AccessKind>(StringComparer.OrdinalIgnoreCase) { [target] = AccessKind.Open | AccessKind.Read };

        AtomicSaves.Mark(accesses, [target], started);

        Assert.False(accesses[target].HasFlag(AccessKind.Modified));
    }
}
