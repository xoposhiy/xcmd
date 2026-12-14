// @implements browse-agentic-skills

using Xcmd.Core.Skills;
using Xcmd.Infrastructure.LocalFiles;

namespace Xcmd.Infrastructure.AgentSkills;

public sealed class AgentSkills : IAgentSkills
{
    private readonly SkillRoots roots;

    public AgentSkills() : this(UserDirectories.Home,
        Environment.GetEnvironmentVariable("CODEX_HOME"),
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"),
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"),
        Environment.GetEnvironmentVariable("JUNIE_EXTENSIONS_DEFAULT_LOCATION"))
    {
    }

    public AgentSkills(string home, string? codexHome = null, string? claudeHome = null, string? configHome = null,
        string? junieExtensions = null)
    {
        roots = new SkillRoots(home, codexHome, claudeHome, configHome, junieExtensions);
    }

    public Task<SkillCatalog> ReadAsync(CancellationToken token) => Task.Run(() => Read(token), token);

    private SkillCatalog Read(CancellationToken token)
    {
        var scan = new SkillScan(token);
        var copies = new Dictionary<string, SkillLocation>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots.List(scan).DistinctBy(root => root.Path, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var file in scan.SkillFiles(root.Path, isRoot: true))
                copies.TryAdd(file, new SkillLocation(file, root.Label, root.Agent, root.Kind));
        }

        var sameInstructions = copies.Values.GroupBy(copy => scan.DefinitionFingerprint(copy.FilePath));
        var fingerprints = sameInstructions.SelectMany(group => group.Key == null || group.Count() == 1
            ? group.Select(copy => (copy, (string?)null))
            : group.Select(copy => (copy, scan.PackageFingerprint(copy.FilePath))));
        return new SkillCatalog(AgentSkillGroups.Merge(fingerprints), scan.UnreadableLocations);
    }
}
