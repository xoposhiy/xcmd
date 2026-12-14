// @implements browse-agentic-skills
namespace Xcmd.Core.Skills;

public enum SkillLocationFilter
{
    Any, Single, Multiple
}
public enum SkillSortColumn
{
    Name, Agents, Source
}

public sealed record SkillSourceChoice(SkillSourceKind Kind, string? Agent = null)
{
    public bool Matches(SkillLocation location) => Kind == location.Kind &&
        (Agent == null || string.Equals(Agent, location.Agent, StringComparison.OrdinalIgnoreCase));
}

public sealed record SkillFilter(string Name = "", IReadOnlyList<string>? Agents = null,
    IReadOnlyList<SkillSourceChoice>? Sources = null, SkillLocationFilter Copies = SkillLocationFilter.Any)
{
    public bool IsActive => Name.Length > 0 || Agents is { Count: > 0 } || Sources is { Count: > 0 } || Copies != SkillLocationFilter.Any;

    public bool Matches(AgentSkill skill) =>
        skill.Name.Contains(Name, StringComparison.OrdinalIgnoreCase) &&
        (Copies == SkillLocationFilter.Any || (Copies == SkillLocationFilter.Multiple) == (skill.Locations.Count > 1)) &&
        skill.Locations.Any(MatchesLocation);

    public string FilePathFor(AgentSkill skill) => skill.Locations.FirstOrDefault(MatchesLocation)?.FilePath ?? skill.FilePath;

    private bool MatchesLocation(SkillLocation location) =>
        (Agents is not { Count: > 0 } || Agents.Contains(location.Agent, StringComparer.OrdinalIgnoreCase)) &&
        (Sources is not { Count: > 0 } || Sources.Any(source => source.Matches(location)));
}
