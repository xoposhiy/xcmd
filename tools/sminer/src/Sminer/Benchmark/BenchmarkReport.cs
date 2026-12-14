// @implements benchmark-file-action-recognition
using System.Globalization;
using Sminer.Review;

namespace Sminer.Benchmark;

internal sealed record ScoredCall(string Agent, string Tool, ComparedPath[] Paths);

internal static class BenchmarkReport
{
    internal sealed record Score(int Matched, int Missed, int Extra, int FullAsPart, int EmptyRead)
    {
        public int Predicted => Matched + Extra;
        public int Reference => Matched + Missed;
        public double? Precision => Predicted > 0 ? (double)Matched / Predicted : null;
        public double? Recall => Reference > 0 ? (double)Matched / Reference : null;
        public double? F1 => Predicted + Reference > 0 ? 2.0 * Matched / (Predicted + Reference) : null;
    }

    internal sealed record ScoreSummary(Score Path, Score Family, Score Action,
        Dictionary<string, Score> ByFamily, Dictionary<string, Score> ByAction);

    public static ScoreSummary Scores(IEnumerable<ScoredCall> calls)
    {
        var outcomes = calls.SelectMany(call => call.Paths).SelectMany(path => path.Outcomes()).ToLookup(outcome => outcome.Level);
        return new(Count(outcomes[ScoreLevel.Path]), Count(outcomes[ScoreLevel.Family]), Count(outcomes[ScoreLevel.Action]),
            Breakdown(outcomes[ScoreLevel.Family]), Breakdown(outcomes[ScoreLevel.Action]));
    }

    internal static void Print(ScoreSummary scores, TextWriter output)
    {
        output.WriteLine();
        output.WriteLine($"{"Measure",-12} {"Precision",9} {"Recall",8} {"F1",8} {"Matched",8} {"Missed",8} {"Extra",8} {"Full->Part",10} {"Empty read",10}");
        Row("Path", scores.Path);
        Row("Family", scores.Family);
        Row("Action", scores.Action);
        foreach (var (name, score) in scores.ByFamily.Concat(scores.ByAction))
            Row(name, score);
        output.WriteLine();

        void Row(string name, Score score) => output.WriteLine(
            $"{name,-12} {Percent(score.Precision),9} {Percent(score.Recall),8} {Percent(score.F1),8} {score.Matched,8} {score.Missed,8} {score.Extra,8} {score.FullAsPart,10} {score.EmptyRead,10}");
        static string Percent(double? value) => value.HasValue
            ? (100 * value.Value).ToString("0.00", CultureInfo.InvariantCulture) + "%" : "-";
    }

    public static object Breakdown(IEnumerable<ScoredCall> calls, Func<ScoredCall, string> key) =>
        calls.GroupBy(key).OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => new { Calls = group.Count(), Scores = Scores(group) });

    public static object Confusion(IEnumerable<ScoredCall> calls) => calls.SelectMany(call => call.Paths)
        .Select(path => path.Confusion()).GroupBy(row => row)
        .OrderByDescending(group => group.Count())
        .Select(group => new
        {
            group.Key.Reference,
            group.Key.Predicted,
            group.Key.CoarseReference,
            group.Key.CoarsePredicted,
            Result = group.Key.Result.ToString(),
            Count = group.Count()
        }).ToArray();

    private static Dictionary<string, Score> Breakdown(IEnumerable<Outcome> outcomes) =>
        outcomes.GroupBy(outcome => outcome.Value!).OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, Count);

    private static Score Count(IEnumerable<Outcome> outcomes)
    {
        var counts = outcomes.ToLookup(outcome => outcome.Result);
        return new(counts[ScoreResult.Matched].Count(), counts[ScoreResult.Missed].Count(), counts[ScoreResult.Extra].Count(),
            counts[ScoreResult.FullAsPart].Count(), counts[ScoreResult.EmptyRead].Count());
    }
}
