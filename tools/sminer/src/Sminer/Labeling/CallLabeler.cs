// @implements collect-file-action-dataset
namespace Sminer.Labeling;

/// <summary>
/// Labels the files of one call by comparing file contents with the call text.
/// See docs/dataset-collector.md, section "Labeling".
/// </summary>
public static class CallLabeler
{
    /// <summary>The share of matched lines that counts as the whole file.</summary>
    public const double FullShare = 0.95;

    /// <summary>
    /// The shortest run of lines that shows a read of a file that the call text
    /// does not name. Two or three common lines, such as <c>return true;</c> or
    /// a <c>using</c> list, often appear in many files of a project.
    /// </summary>
    public const int MinUnnamedRun = 3;

    private const int MaxSamples = 3;

    public static IReadOnlyList<FileLabel> Label(CallText call, IEnumerable<Candidate> candidates) =>
        Run(call, candidates).Labels;

    /// <summary>
    /// Labels the call and returns the candidates that can change the labels:
    /// mentioned files, files that share a line with the call text, and read
    /// files that a written file can be a copy of. The labels of the relevant
    /// candidates alone are the same.
    /// </summary>
    public static (IReadOnlyList<FileLabel> Labels, IReadOnlyList<Candidate> Relevant) Run(CallText call, IEnumerable<Candidate> candidates)
    {
        var input = new CallLines(call.Input);
        var output = new CallLines(call.Output);
        var available = candidates.ToList();
        MarkSuffixMentions(call, available);
        var imageRead = ToolResultLabel(available, call.DeliveredImagePath, FileAction.ReadFull);
        var confirmedWrite = call.ConfirmedWrite is { } write ? ToolResultLabel(available, write.Path, write.Action) : null;
        var files = available
            .Select(candidate => (Candidate: candidate, Lines: candidate.Content is { } content ? new FileLines(content) : null))
            .ToList();
        var context = new LabelingContext
        {
            Input = input,
            Output = output,
            Files = files,
            ImageRead = imageRead,
            ConfirmedWrite = confirmedWrite,
            OutputReads = ExplainOutput(output, files)
        };
        return (Label(context), Relevant(context));
    }

    private static void MarkSuffixMentions(CallText call, List<Candidate> available)
    {
        var suffixMentions = PathMentions.FindAccessed(call.Input + "\n" + call.Output, available
            .Where(candidate => candidate.Accesses != AccessKind.None)
            .Select(candidate => (candidate.Path, candidate.Accesses))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < available.Count; index++)
        {
            var candidate = available[index];
            if (suffixMentions.Contains(candidate.Path))
                available[index] = candidate with
                {
                    Mentioned = true
                };
        }
    }

    private static IReadOnlyList<Candidate> Relevant(LabelingContext context)
    {
        var written = context.Files.Where(file => file.Candidate is { Written: true, Mentioned: true } && file.Lines is { Count: > 0 }).ToList();
        return context.Files
            .Where(file => file.Candidate.Mentioned || MatchesPath(context.ImageRead, file.Candidate) || MatchesPath(context.ConfirmedWrite, file.Candidate)
                || file.Lines is { } lines && (lines.SharesAnyLine(context.Input) || lines.SharesAnyLine(context.Output)
                    || file.Candidate.Read && written.Any(copy => copy.Lines!.SameLines(lines))))
            .Select(file => file.Candidate)
            .ToList();
    }

    private static FileLabel? ToolResultLabel(List<Candidate> candidates, string? path, FileAction action)
    {
        if (path == null)
            return null;
        var candidate = candidates.FirstOrDefault(file => SamePath(file.Path, path));
        if (candidate == null)
        {
            candidate = new(path, AccessKind.None, true, null);
            candidates.Add(candidate);
        }
        return Labeled(candidate with
        {
            Mentioned = true
        }, action, Coverage.Empty, LabelBasis.ToolResult);
    }

    private static bool MatchesPath(FileLabel? label, Candidate candidate) =>
        label != null && SamePath(label.Path, candidate.Path);

    private static bool SamePath(string first, string second) =>
        string.Equals(first.Replace('\\', '/'), second.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private sealed class LabelingContext
    {
        internal required CallLines Input
        {
            get; init;
        }
        internal required CallLines Output
        {
            get; init;
        }
        internal required List<(Candidate Candidate, FileLines? Lines)> Files
        {
            get; init;
        }
        internal required FileLabel? ImageRead
        {
            get; init;
        }
        internal required FileLabel? ConfirmedWrite
        {
            get; init;
        }
        internal required Dictionary<Candidate, LineClaim> OutputReads
        {
            get; init;
        }
        internal List<FileLabel> Labels { get; } = [];
    }

    private sealed record OutputSource(Candidate Candidate, FileLines Lines, IReadOnlyList<LineBlock> Blocks);

    private static IReadOnlyList<FileLabel> Label(LabelingContext context)
    {
        if (context.ImageRead != null)
            context.Labels.Add(context.ImageRead);
        foreach (var (candidate, lines) in context.Files)
            AddCandidateLabels(context, candidate, lines);
        return context.Labels;
    }

    private static void AddCandidateLabels(LabelingContext context, Candidate candidate, FileLines? lines)
    {
        var found = MatchesPath(context.ImageRead, candidate);
        if (!found)
            found = AddReadLabel(context, candidate);
        found = AddWriteLabel(context, candidate, lines) || found;
        if (!found && candidate.Mentioned)
            context.Labels.Add(Labeled(candidate, null, Coverage.Empty, LabelBasis.Mention));
    }

    private static bool AddReadLabel(LabelingContext context, Candidate candidate)
    {
        if (!context.OutputReads.TryGetValue(candidate, out var read))
            return false;
        var coverage = read.Coverage(context.Output, MaxSamples);
        var action = coverage.Share >= FullShare ? FileAction.ReadFull : FileAction.ReadPart;
        context.Labels.Add(Labeled(candidate, action, coverage, LabelBasis.Content));
        return true;
    }

    private static bool AddWriteLabel(LabelingContext context, Candidate candidate, FileLines? lines)
    {
        var observedWrite = candidate is { Written: true, Mentioned: true } ? WriteLabel(context, candidate, lines) : null;
        var write = MatchesPath(context.ConfirmedWrite, candidate) && observedWrite?.Action != context.ConfirmedWrite?.Action
            ? context.ConfirmedWrite : observedWrite;
        if (write == null)
            return false;
        context.Labels.Add(write);
        return true;
    }

    /// <summary>
    /// Finds which files gave the output. Each output line goes to at most one
    /// file. The file that gives the most free output lines takes them first,
    /// so files that only share common lines with the real source get nothing.
    /// Long runs go first for all files. Then mentioned files take the short
    /// runs that are left, such as single lines of a grep result.
    /// </summary>
    private static Dictionary<Candidate, LineClaim> ExplainOutput(CallLines output, List<(Candidate Candidate, FileLines? Lines)> files)
    {
        var sources = OutputSources(output, files);
        var claims = ClaimOutputLines(sources, output.Count);
        return sources
            .Where(source => claims.ContainsKey(source.Candidate))
            .ToDictionary(source => source.Candidate, source => new LineClaim(source.Lines, [.. claims[source.Candidate].Order()]));
    }

    private static List<OutputSource> OutputSources(CallLines output, List<(Candidate Candidate, FileLines? Lines)> files) =>
        files
            .Where(file => file.Lines is not null && (file.Candidate.Mentioned || file.Candidate.Read))
            .Select(file => new OutputSource(file.Candidate, file.Lines!, LineMatching.Blocks(file.Lines!, output)))
            .Where(source => source.Blocks.Count > 0)
            .ToList();

    private static Dictionary<Candidate, List<(int, int)>> ClaimOutputLines(List<OutputSource> sources, int outputCount)
    {
        var taken = new bool[outputCount];
        var claims = new Dictionary<Candidate, List<(int, int)>>();
        ClaimPhase(sources, MinUnnamedRun, taken, claims);
        ClaimPhase(sources, 1, taken, claims);
        return claims;
    }

    private static void ClaimPhase(List<OutputSource> sources, int phase, bool[] taken, Dictionary<Candidate, List<(int, int)>> claims)
    {
        var open = sources
            .Where(source => phase >= MinRun(source.Candidate) && source.Blocks.Any(block => block.Length >= phase))
            .ToList();
        while (open.Count > 0)
        {
            var best = FindBestClaim(open, phase, taken, claims);
            if (best.Claim is null)
                return;
            if (!claims.TryGetValue(best.Source.Candidate, out var pairs))
                claims[best.Source.Candidate] = pairs = [];
            pairs.AddRange(best.Claim.Pairs);
            foreach (var (textPosition, _) in best.Claim.Pairs)
                taken[textPosition] = true;
            open.Remove(best.Source);
        }
    }

    private static (OutputSource Source, LineClaim Claim) FindBestClaim(List<OutputSource> open, int phase, bool[] taken,
        Dictionary<Candidate, List<(int, int)>> claims) =>
        open
            .Select(source => (Source: source, Claim: LineClaim.Make(source.Lines, source.Blocks, taken, phase, Used(claims, source.Candidate, source.Lines))))
            .Where(option => !option.Claim.IsEmpty)
            .OrderByDescending(option => option.Claim.Pairs.Count)
            .ThenByDescending(option => option.Source.Candidate.Mentioned)
            .ThenByDescending(option => option.Source.Candidate.Read)
            .ThenBy(option => option.Source.Candidate.Path, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

    private static bool[] Used(Dictionary<Candidate, List<(int, int)>> claims, Candidate candidate, FileLines lines)
    {
        var used = new bool[lines.Count];
        if (claims.TryGetValue(candidate, out var pairs))
            foreach (var (_, filePosition) in pairs)
                used[filePosition] = true;
        return used;
    }

    private static int MinRun(Candidate candidate) => candidate.Mentioned ? 1 : MinUnnamedRun;

    /// <summary>
    /// A written file gets its action from the new lines in the call input.
    /// When the input does not show them, for example after a <c>&gt;</c>
    /// redirect, the file accesses decide.
    /// </summary>
    private static FileLabel? WriteLabel(LabelingContext context, Candidate candidate, FileLines? lines)
    {
        if (lines is not null)
        {
            var claim = LineClaim.Make(lines, LineMatching.Blocks(lines, context.Input), new bool[context.Input.Count], minRun: 1, new bool[lines.Count]);
            if (!claim.IsEmpty)
            {
                var coverage = claim.Coverage(context.Input, MaxSamples);
                var whole = lines.DistinctCount > 0 && (double)claim.LongestRun / lines.DistinctCount >= FullShare;
                return Labeled(candidate, whole ? FileAction.WriteFull : FileAction.WritePart, coverage, LabelBasis.Content);
            }
            if (IsCopy(candidate, lines, context.Files))
                return null;
        }

        var accesses = candidate.Accesses;
        if (accesses.HasFlag(AccessKind.ReadBeforeWrite))
            return Labeled(candidate, FileAction.WritePart, Coverage.Empty, LabelBasis.Accesses);
        var replaced = accesses.HasFlag(AccessKind.Replace) || !accesses.HasFlag(AccessKind.Write);
        return Labeled(candidate, replaced ? FileAction.WriteFull : FileAction.WritePart, Coverage.Empty, LabelBasis.Accesses);
    }

    /// <summary>A written file with the same lines as a file that the call read is a copy.</summary>
    private static bool IsCopy(Candidate written, FileLines lines, List<(Candidate Candidate, FileLines? Lines)> files) =>
        lines.Count > 0 && files.Any(file =>
            file.Candidate != written && file.Candidate.Read && file.Lines is { } other && other.SameLines(lines));

    private static FileLabel Labeled(Candidate candidate, FileAction? action, Coverage coverage, LabelBasis basis) =>
        new(candidate.Path, action, candidate.Accesses, candidate.Mentioned, coverage, basis,
            candidate.Content is { } content ? System.Text.Encoding.UTF8.GetByteCount(content) : null);
}
