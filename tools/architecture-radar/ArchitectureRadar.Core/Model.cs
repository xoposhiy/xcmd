// @implements code-health, quality-checks
namespace ArchitectureRadar.Core;

public enum ModuleKind
{
    Assembly, Namespace, File, Function, Story
}
public enum Level
{
    Ok, Poor, Critical
}

public sealed record Location(string Path, int Line)
{
    public override string ToString() => $"{Path}:{Line}";
}

public sealed record Module(ModuleKind Kind, string Id, string Name, Location? Location = null)
{
    public string Label => Kind == ModuleKind.Function ? $"{Location} {Name}" : Name;
}

public sealed record Function(string Id, string Name, Location Location, string Namespace, int Sloc, int Parameters, int Complexity);

public sealed record SourceFile(string Path, string Assembly, bool Measured, bool NeedsStory, int Sloc,
    IReadOnlyDictionary<string, int> NamespaceSloc, IReadOnlyList<Function> Functions,
    IReadOnlyList<string> Stories, IReadOnlyList<CodeToken> Tokens, IReadOnlyList<TypeId> DeclaredTypes,
    IReadOnlyList<TypeUse> Uses);

public readonly record struct CodeToken(string Value, int Line);
public readonly record struct TypeId(string Assembly, string Name, string Namespace);
public sealed record TypeUse(string FromNamespace, TypeId Target, Location Location);
public sealed record SourceModel(IReadOnlyList<string> Assemblies, IReadOnlyList<SourceFile> Files, IReadOnlySet<string> KnownNamespaces);

public sealed record Metric(string Id, string Name, string Definition, ModuleKind[] Kinds);

public sealed record Reading(Module Module, int Value, Level Level, string? Detail = null,
    IReadOnlyList<string>? Members = null, IReadOnlyList<Dependency>? Evidence = null, MetricException? Exception = null,
    string? Key = null)
{
    public bool Hot => Level != Level.Ok && Exception is null;
}

public sealed record Dependency(string From, string To, Location Location);
public sealed record Category(Metric Metric, IReadOnlyList<Reading> Readings);
public sealed record Report(string[] Scope, int Files, IReadOnlyList<Category> Categories, IReadOnlyList<string> Problems)
{
    public int Critical => Categories.Sum(category => category.Readings.Count(reading => reading.Hot && reading.Level == Level.Critical));
    public int Poor => Categories.Sum(category => category.Readings.Count(reading => reading.Hot && reading.Level == Level.Poor));
    public bool Failed => Critical > 0 || Problems.Count > 0;
}
