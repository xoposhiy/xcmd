// @implements code-health, quality-checks
namespace ArchitectureRadar.Core;

public static class Metrics
{
    public static readonly Metric Sloc = new("sloc", "SLOC",
        "Nonblank source lines with active C# tokens or preprocessor directives in an exact namespace, file or function.",
        [ModuleKind.Namespace, ModuleKind.File, ModuleKind.Function]);
    public static readonly Metric Parameters = new("parameters", "Function parameters",
        "Number of parameters of one function.", [ModuleKind.Function]);
    public static readonly Metric Cognitive = new("cognitive", "Function cognitive complexity",
        "Control flow in one function, with more weight for nesting.", [ModuleKind.Function]);
    public static readonly Metric ModuleComplexity = new("moduleComplexity", "Module complexity",
        "Sum of function cognitive complexity in an assembly, exact namespace or file.",
        [ModuleKind.Assembly, ModuleKind.Namespace, ModuleKind.File]);
    public static readonly Metric Duplicates = new("duplicateBlocks", "Duplicate blocks",
        "Repeated blocks of code tokens in a file, with local variable names ignored.", [ModuleKind.File]);
    public static readonly Metric FileClusters = new("fileClusterSloc", "File coupling clusters",
        "Total SLOC in a cluster of files that depend on each other.", [ModuleKind.File]);
    public static readonly Metric NamespaceClusters = new("namespaceClusterSize", "Namespace coupling clusters",
        "Number of exact namespaces in a cluster that depend on each other.", [ModuleKind.Namespace]);
    public static readonly Metric Tangling = new("storyTangling", "Story tangling",
        "File complexity multiplied by the number of additional stories, summed for each exact namespace.",
        [ModuleKind.File, ModuleKind.Namespace]);
    public static readonly Metric Scattering = new("storyScattering", "Story scattering",
        "Sum of the complexity of a story's files except its most complex file.", [ModuleKind.Story]);
    public static readonly Metric MissingStory = new("missingStory", "Files without a story",
        "Production files with no story tag in the header.", []);
    public static readonly Metric Rules = new("dependencyRules", "Dependency rules",
        "Code must not use namespaces that the configured rules forbid.", []);

    public static IReadOnlyList<Metric> All
    {
        get;
    } =
        [Sloc, Parameters, Cognitive, ModuleComplexity, Duplicates, FileClusters, NamespaceClusters, Tangling, Scattering, MissingStory, Rules];
}
