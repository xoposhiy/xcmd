// @tests benchmark-file-action-recognition
using Sminer.Benchmark;

namespace Sminer.Tests;

/// <summary>The review app scores a path on the levels of the recognizer benchmark.</summary>
public class RecognizerScoreTests
{
    private static ComparedPath Path(string?[] dataset, string?[] recognizer, long? size = 100) => new(@"C:\repo\README.md", dataset, recognizer, [], size);

    private static Outcome Path(ScoreResult result) => new(ScoreLevel.Path, null, result);
    private static Outcome Family(string family, ScoreResult result) => new(ScoreLevel.Family, family, result);
    private static Outcome Action(string action, ScoreResult result) => new(ScoreLevel.Action, action, result);

    [Fact]
    public void Same_actions_match_on_every_level() =>
        Assert.Equal(
            [Path(ScoreResult.Matched), Family("Read", ScoreResult.Matched), Action("Read.Part", ScoreResult.Matched)],
            Path(["Read.Part"], ["Read.Part"]).Outcomes());

    [Fact]
    public void Another_action_of_the_same_family_matches_only_the_path_and_the_family() =>
        Assert.Equal(
            [Path(ScoreResult.Matched), Family("Read", ScoreResult.Matched),
             Action("Read.Full", ScoreResult.Extra), Action("Read.Part", ScoreResult.Missed)],
            Path(["Read.Part"], ["Read.Full"]).Outcomes());

    [Fact]
    public void A_full_action_predicted_as_part_is_its_own_group() =>
        Assert.Equal(
            [Path(ScoreResult.Matched), Family("Write", ScoreResult.Matched), Action("Write.Full", ScoreResult.FullAsPart)],
            Path(["Write.Full"], ["Write.Part"]).Outcomes());

    [Fact]
    public void A_predicted_read_of_an_empty_file_is_not_an_error() =>
        Assert.Equal(
            [Path(ScoreResult.Matched), Family("Read", ScoreResult.EmptyRead), Action("Read.Part", ScoreResult.EmptyRead)],
            Path([null], ["Read.Part"], size: 0).Outcomes());

    [Fact]
    public void A_predicted_read_of_a_file_with_content_stays_extra() =>
        Assert.Equal(
            [Path(ScoreResult.Matched), Family("Read", ScoreResult.Extra), Action("Read.Part", ScoreResult.Extra)],
            Path([null], ["Read.Part"]).Outcomes());

    [Fact]
    public void A_path_without_an_action_counts_only_on_the_path_level() =>
        Assert.Equal([Path(ScoreResult.Missed)], Path([null], []).Outcomes());

    [Fact]
    public void A_predicted_path_outside_the_dataset_is_extra() =>
        Assert.Equal(
            [Path(ScoreResult.Extra), Family("Write", ScoreResult.Extra), Action("Write.Full", ScoreResult.Extra)],
            Path([], ["Write.Full"]).Outcomes());

    [Fact]
    public void Confusion_uses_actions_and_families_with_none_and_path_only() =>
        Assert.Equal(
            new Confusion("Path only", "Read.Part + Write.Full", "Path only", "Read + Write", ScoreResult.Extra),
            Path([null], ["Read.Part", "Write.Full"]).Confusion());

    [Fact]
    public void Confusion_of_a_full_action_predicted_as_part_is_its_own_group() =>
        Assert.Equal(
            new Confusion("Read.Full", "Read.Part", "Read", "Read", ScoreResult.FullAsPart),
            Path(["Read.Full"], ["Read.Part"]).Confusion());

    [Fact]
    public void Confusion_of_a_missing_path_is_none() =>
        Assert.Equal(
            new Confusion("Write.Part", Confusion.None, "Write", Confusion.None, ScoreResult.Missed),
            Path(["Write.Part"], []).Confusion());

    [Fact]
    public void A_full_action_absorbs_the_part_action_of_the_same_family() =>
        Assert.Collection(RecognizerScoring.FullAbsorbsPart(["Read.Part", "Write.Part", "Read.Full"]),
            action => Assert.Equal("Read.Full", action), action => Assert.Equal("Write.Part", action));
}
