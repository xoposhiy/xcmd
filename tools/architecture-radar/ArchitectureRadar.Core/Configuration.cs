// @implements code-health, quality-checks
namespace ArchitectureRadar.Core;

public sealed record CodeScope(string[] Measure, string[]? RulesOnly = null, string[]? RequireStories = null);
public sealed record DuplicateSettings(int MinimumTokens);
public sealed record ForbidRule(string From, string[] To);
public sealed record AllowOnlyRule(string From, string[]? Shared = null, Dictionary<string, string[]>? Allow = null,
    string[]? Within = null, int? ModuleDepth = null);
public sealed record Rule(ForbidRule? Forbid = null, AllowOnlyRule? AllowOnly = null);
public sealed record MetricException(string Module, string Metric, int Allowed, string Reason, ModuleKind? Kind = null);

public sealed record RadarConfiguration(
    CodeScope Code, string StoryTag, DuplicateSettings Duplicates,
    Dictionary<string, Dictionary<ModuleKind, int[]>> Levels, Rule[] Rules, MetricException[] Exceptions)
{
    public (int Ok, int Poor) Limits(Metric metric, ModuleKind kind)
    {
        var limits = Levels[metric.Id][kind];
        return (limits[0], limits[1]);
    }

    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        ValidateScope(problems);
        ValidateLevels(problems);
        ValidateRules(problems);
        ValidateExceptions(problems);
        return problems;
    }

    private void ValidateScope(List<string> problems)
    {
        if (Code?.Measure is not { Length: > 0 })
            problems.Add("Select at least one project in code.measure.");
        if (string.IsNullOrWhiteSpace(StoryTag) || StoryTag.Any(char.IsWhiteSpace))
            problems.Add("storyTag must be one nonempty word.");
        if (Duplicates is null || Duplicates.MinimumTokens < 1)
            problems.Add("duplicates.minimumTokens must be positive.");
    }

    private static readonly Dictionary<string, Metric> MeasuredMetrics = Metrics.All
        .Where(metric => metric.Kinds.Length > 0).ToDictionary(metric => metric.Id, StringComparer.Ordinal);

    private void ValidateLevels(List<string> problems)
    {
        foreach (var (name, levels) in Levels ?? [])
            ValidateMetricLevels(name, levels, problems);
        foreach (var metric in MeasuredMetrics.Values)
            foreach (var kind in metric.Kinds.Where(kind => !HasLimits(metric, kind)))
                problems.Add($"Missing limits for {metric.Id}/{kind}.");
    }

    private static void ValidateMetricLevels(string name, Dictionary<ModuleKind, int[]>? levels, List<string> problems)
    {
        if (!MeasuredMetrics.TryGetValue(name, out var metric))
        {
            problems.Add($"Unknown metric '{name}' in levels.");
            return;
        }
        foreach (var (kind, _) in (levels ?? []).Where(entry => !ValidLimits(metric, entry.Key, entry.Value)))
            problems.Add($"Invalid limits for {name}/{kind}.");
    }

    private bool HasLimits(Metric metric, ModuleKind kind) =>
        Levels is not null && Levels.TryGetValue(metric.Id, out var limits) && limits is not null && limits.ContainsKey(kind);

    private static bool ValidLimits(Metric metric, ModuleKind kind, int[] limits) =>
        metric.Kinds.Contains(kind) && limits is [>= 0, >= 0] && limits[0] <= limits[1] &&
        (metric != Metrics.NamespaceClusters || limits[0] <= 1);

    private void ValidateRules(List<string> problems)
    {
        if (Rules is null)
            problems.Add("rules must be an array.");
        foreach (var rule in Rules ?? [])
        {
            if (rule is not ({ Forbid: not null, AllowOnly: null } or { Forbid: null, AllowOnly: not null }))
                problems.Add("Each rule must have exactly one of forbid or allowOnly.");
            if (rule?.Forbid is { To: not { Length: > 0 } })
                problems.Add("A forbid rule needs a target.");
            if (rule?.AllowOnly is { ModuleDepth: <= 0 })
                problems.Add("allowOnly.moduleDepth must be positive.");
            if (rule?.AllowOnly?.Allow?.Values.Any(patterns => patterns is null) == true)
                problems.Add("Each allowOnly.allow entry must be an array of namespace patterns.");
            foreach (var pattern in NamespacePattern.All(rule).Where(pattern => !NamespacePattern.Valid(pattern)))
                problems.Add($"Invalid namespace pattern '{pattern}'.");
        }
    }

    private void ValidateExceptions(List<string> problems)
    {
        if (Exceptions is null)
            problems.Add("exceptions must be an array.");
        foreach (var exception in Exceptions ?? [])
        {
            if (exception is null || string.IsNullOrWhiteSpace(exception.Reason) || string.IsNullOrWhiteSpace(exception.Module) ||
                exception.Allowed < 0 || !MeasuredMetrics.ContainsKey(exception.Metric ?? ""))
                problems.Add("Each exception needs a module, metric, nonnegative allowance and reason.");
        }
    }
}

public static class NamespacePattern
{
    public static bool Valid(string? pattern) => pattern is "<global>" ||
        !string.IsNullOrEmpty(pattern) && pattern.Split('.').All(segment =>
            segment is "*" or "**" || segment.Length > 0 && segment.All(character => char.IsLetterOrDigit(character) || character == '_'));

    public static bool Matches(string pattern, string name)
    {
        if (pattern == name || pattern == "**")
            return true;
        if (!pattern.Contains('*'))
            return false;
        return Matches(pattern.Split('.'), 0, name.Split('.'), 0);
    }

    public static IEnumerable<string> All(Rule? rule)
    {
        if (rule?.Forbid is { } forbid)
            return (forbid.To ?? []).Prepend(forbid.From);
        if (rule?.AllowOnly is not { } allow)
            return [];
        return (allow.Shared ?? []).Concat(allow.Within ?? []).Concat((allow.Allow ?? []).Keys)
            .Concat((allow.Allow ?? []).Values.SelectMany(patterns => patterns ?? [])).Prepend(allow.From);
    }

    private static bool Matches(string[] pattern, int part, string[] name, int segment)
    {
        if (part == pattern.Length)
            return segment == name.Length;
        if (pattern[part] == "**")
            return Matches(pattern, part + 1, name, segment) || segment < name.Length && Matches(pattern, part, name, segment + 1);
        return segment < name.Length && (pattern[part] == "*" || pattern[part] == name[segment])
            && Matches(pattern, part + 1, name, segment + 1);
    }
}
