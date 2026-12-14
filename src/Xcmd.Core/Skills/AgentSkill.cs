// @implements browse-agentic-skills
namespace Xcmd.Core.Skills;

public enum SkillSourceKind
{
    BuiltIn, Plugin, Personal
}

public sealed record SkillLocation(string FilePath, string Source, string Agent, SkillSourceKind Kind)
{
    public static IEnumerable<string> OrderAgents(IEnumerable<string> agents) => agents
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(agent => agent.StartsWith('.')).ThenBy(agent => agent, StringComparer.OrdinalIgnoreCase);
}

public sealed record AgentSkill(string Name, IReadOnlyList<SkillLocation> Locations)
{
    public string AgentsText => string.Join(", ", SkillLocation.OrderAgents(Locations.Select(location => location.Agent)));
    public string FilePath => Locations[0].FilePath;
    public string SourceText => string.Join(", ", Locations.Select(location => location.Source).Distinct(StringComparer.OrdinalIgnoreCase));
}

public sealed record SkillCatalog(IReadOnlyList<AgentSkill> Skills, int UnreadableLocations);

public interface IAgentSkills
{
    Task<SkillCatalog> ReadAsync(CancellationToken token);
}

public static class AgentSkillGroups
{
    public static AgentSkill[] Merge(IEnumerable<(SkillLocation Location, string? Fingerprint)> copies) =>
        copies.GroupBy(copy => (copy.Fingerprint, UniquePath: copy.Fingerprint == null ? copy.Location.FilePath : null))
            .Select(group => group.Select(copy => copy.Location)
                .OrderBy(location => location.Source, StringComparer.OrdinalIgnoreCase)
                .ThenBy(location => location.FilePath, StringComparer.OrdinalIgnoreCase).ToArray())
            .Select(locations => new AgentSkill(Path.GetFileName(Path.GetDirectoryName(locations[0].FilePath))!, locations))
            .OrderBy(skill => skill.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(skill => skill.FilePath, StringComparer.OrdinalIgnoreCase).ToArray();
}
