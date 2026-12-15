// @implements code-health, quality-checks
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Microsoft.Extensions.FileSystemGlobbing;
using ArchitectureRadar.Core;

namespace ArchitectureRadar.Infrastructure;

public sealed record ProjectSelection(string Path, bool Measure, bool NeedsStory);

public static class Repository
{
    private const string ConfigName = "architecture-radar.json";

    public static JsonSerializerOptions Json
    {
        get;
    } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static string FindRoot(string directory)
    {
        for (var candidate = new DirectoryInfo(directory); candidate is not null; candidate = candidate.Parent)
        {
            if (File.Exists(Path.Combine(candidate.FullName, ConfigName)))
                return candidate.FullName;
        }
        throw new InvalidDataException($"No {ConfigName} was found in '{directory}' or a parent directory.");
    }

    public static async Task<RadarConfiguration> ReadConfiguration(string root)
    {
        await using var stream = File.OpenRead(Path.Combine(root, ConfigName));
        return await JsonSerializer.DeserializeAsync<RadarConfiguration>(stream, Json)
            ?? throw new InvalidDataException($"{ConfigName} must contain a configuration object.");
    }

    public static (ProjectSelection[] Projects, string[] Problems) SelectProjects(string root, CodeScope scope)
    {
        var problems = new List<string>();
        var paths = new Dictionary<string, ProjectRoles>(StringComparer.OrdinalIgnoreCase);
        var projects = FindProjects(root).Select(path => Relative(root, path)).ToArray();
        AddRole(scope.Measure, "measure", new ProjectRoles(Measure: true));
        AddRole(scope.RulesOnly ?? [], "rulesOnly", new ProjectRoles(RulesOnly: true));
        AddRole(scope.RequireStories ?? scope.Measure, "requireStories", new ProjectRoles(NeedsStory: true));
        foreach (var (path, selected) in paths)
        {
            if (selected.Measure && selected.RulesOnly)
                problems.Add($"Project '{path}' is in both measure and rulesOnly.");
            if (!selected.Measure && selected.NeedsStory)
                problems.Add($"Project '{path}' requires stories but is outside measure.");
        }
        return (paths.Where(item => item.Value.Measure || item.Value.RulesOnly).OrderBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => new ProjectSelection(item.Key, item.Value.Measure, item.Value.NeedsStory)).ToArray(), problems.ToArray());

        void AddRole(string[] patterns, string name, ProjectRoles role)
        {
            foreach (var pattern in patterns)
            {
                foreach (var match in MatchProjects(projects, pattern, name, problems))
                    paths[match] = paths.GetValueOrDefault(match).With(role);
            }
        }
    }

    private static IEnumerable<string> MatchProjects(string[] projects, string pattern, string name, List<string> problems)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Contains('\\') || pattern.StartsWith('/') ||
            pattern.Split('/').Any(part => part is "." or ".." or ""))
        {
            problems.Add($"Invalid project pattern '{pattern}' in code.{name}.");
            return [];
        }

        var matches = new Matcher(StringComparison.OrdinalIgnoreCase).AddInclude(pattern).Match(projects).Files.Select(match => match.Path).ToArray();
        if (matches.Length == 0)
            problems.Add($"Project pattern '{pattern}' in code.{name} matches no projects.");
        return matches;
    }

    private readonly record struct ProjectRoles(bool Measure = false, bool RulesOnly = false, bool NeedsStory = false)
    {
        public ProjectRoles With(ProjectRoles other) =>
            new(Measure || other.Measure, RulesOnly || other.RulesOnly, NeedsStory || other.NeedsStory);
    }

    public static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    internal static void WriteSolution(string path, string root, IEnumerable<ProjectSelection> projects)
    {
        new XElement("Solution", projects.Select(project => new XElement("Project",
            new XAttribute("Path", Path.GetFullPath(project.Path, root).Replace('\\', '/'))))).Save(path);
    }

    public static bool Generated(string path) => path.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".g.i.cs", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase) ||
        path.Split('/', '\\').Any(name => name.Equals("bin", StringComparison.OrdinalIgnoreCase) || name.Equals("obj", StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> FindProjects(string root)
    {
        foreach (var project in Directory.EnumerateFiles(root, "*.csproj"))
            yield return project;
        foreach (var directory in Directory.EnumerateDirectories(root, "*", new EnumerationOptions
        {
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden
        }))
        {
            var name = Path.GetFileName(directory);
            if (name.StartsWith('.') || name is "artifacts" or "releases" or "node_modules" || Generated(name))
                continue;
            foreach (var project in FindProjects(directory))
                yield return project;
        }
    }
}
