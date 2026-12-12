// @tests benchmark-file-action-recognition
using Sminer.Tests.Infrastructure;

namespace Sminer.Tests;

public sealed class BenchmarkTests
{
    [Fact]
    public void Replaying_a_snapshot_keeps_the_call_labels_and_transcript_prefix()
    {
        using var fixture = new BenchmarkFixture();
        var baseline = fixture.Run("baseline");
        Assert.Equal(1, baseline.Count("scoredCalls"));
        Assert.Equal(1, baseline.Count("unmatchedCalls"));
        Assert.Equal("Write.Full", baseline.ActionFor("write"));

        fixture.AppendCall();
        var replay = fixture.Run("replay", snapshot: baseline.Summary);
        Assert.Equal(baseline.Predictions, replay.Predictions);
        Assert.Equal(2, replay.Count("datasetCalls"));
        Assert.Equal(1, replay.Count("scoredCalls"));

        var refreshed = fixture.Run("refresh", callsFrom: baseline.Summary);
        Assert.Equal(2, refreshed.Count("datasetCalls"));
        Assert.Equal(2, refreshed.Count("scoredCalls"));
        Assert.Equal("Write.Part", refreshed.ActionFor("edit"));
    }

    [Fact]
    public void The_console_shows_the_scores_and_the_run_path()
    {
        using var fixture = new BenchmarkFixture();
        var run = fixture.Run("baseline");

        Assert.Contains("1/2 calls scored.", run.Console);
        Assert.Contains("Precision", run.Console);
        Assert.Contains("Write.Full", run.Console);
        Assert.Contains("100.00%", run.Console);
        Assert.EndsWith(run.Directory, run.Console.TrimEnd());
    }

    [Fact]
    public void Each_run_keeps_its_dataset_labels_after_relabeling()
    {
        using var fixture = new BenchmarkFixture();
        var first = fixture.Run("first");
        fixture.RelabelWrite();
        var second = fixture.Run("second");

        Assert.Equal(2, first.Calls.Length);
        Assert.Contains("Write.Full", first.Calls[0]);
        Assert.Contains("Write.Part", second.Calls[0]);
        Assert.Equal(first.Predictions, second.Predictions);
    }

    [Fact]
    public void Differences_filters_a_saved_run_and_shows_the_call_evidence()
    {
        using var fixture = new BenchmarkFixture(expectedWrite: "Write.Part");
        var run = fixture.Run("baseline");
        fixture.AppendCall();

        var misses = fixture.Differences(run, "--tool", "Write", "--result", "missed", "--value", "Write.Part", "--details");
        Assert.Contains("1 in 1 of 1 compared calls", misses);
        Assert.Contains("missed Write.Part  C:/repo/a.md", misses);
        Assert.Contains("Dataset [Write.Part]  Recognizer [Write.Full]", misses);
        Assert.Contains("Written", misses);
        Assert.DoesNotContain("Edited", misses);

        var counts = fixture.Differences(run, "--result", "extra", "--limit", "0");
        Assert.Contains("1 in 1 of 1 compared calls", counts);
        Assert.Contains("Claude / Write: 1 in 1 calls", counts);
        Assert.DoesNotContain("C:/repo/a.md", counts);

        var paths = fixture.Differences(run, "--level", "path");
        Assert.Contains("0 in 0 of 1 compared calls", paths);
    }
}
