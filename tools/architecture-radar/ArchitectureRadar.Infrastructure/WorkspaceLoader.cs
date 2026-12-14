// @implements code-health, quality-checks
using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;
using ArchitectureRadar.Core;

namespace ArchitectureRadar.Infrastructure;

public static class WorkspaceLoader
{
    public static async Task<Report> Measure(string root, RadarConfiguration configuration, bool baseline = false,
        bool includeClusterEvidence = false)
    {
        var errors = configuration.Validate();
        if (errors.Count != 0)
            return new Report([], 0, [], errors);

        var (projects, selectionProblems) = Repository.SelectProjects(root, configuration.Code);
        var scope = projects.Where(project => project.Measure).Select(project => project.Path.Split('/')[0])
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (projects.Length == 0 || !baseline && selectionProblems.Length > 0)
            return new Report(scope, 0, [], selectionProblems);
        using var workspace = MSBuildWorkspace.Create(new Dictionary<string, string>
        {
            ["Configuration"] = "Release",
            ["NuGetAudit"] = "false",
            ["RunAnalyzers"] = "false"
        });
        var diagnostics = new ConcurrentQueue<WorkspaceDiagnostic>();
        using var registration = workspace.RegisterWorkspaceFailedHandler(args => diagnostics.Enqueue(args.Diagnostic));
        var solution = await OpenSolution(workspace, root, projects);

        var known = new HashSet<string>(StringComparer.Ordinal);
        var assemblies = new HashSet<AssemblyIdentity>();
        var measured = new List<string>();
        var documents = new List<(Document Source, SourceAnalysis Analysis, ProjectSelection Selection)>();
        var selected = projects.Select(selection =>
        {
            var path = Path.GetFullPath(selection.Path, root);
            var project = solution.Projects.FirstOrDefault(project => string.Equals(project.FilePath, path, StringComparison.OrdinalIgnoreCase));
            if (project is null)
                throw new InvalidDataException($"Could not load {selection.Path}.");
            return (selection, project);
        });
        var loaded = await Task.WhenAll(selected.Select(async item =>
        {
            var (selection, project) = item;
            var compilation = await project.GetCompilationAsync()
                ?? throw new InvalidDataException($"Could not compile the source model for {selection.Path}.");
            return (selection, project, compilation);
        }));
        foreach (var (selection, project, compilation) in loaded)
        {
            if (selection.Measure)
                measured.Add(compilation.AssemblyName!);
            foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
            {
                if (assemblies.Add(assembly.Identity))
                    Visit(assembly.GlobalNamespace, known);
            }

            var analysis = new SourceAnalysis(compilation);
            documents.AddRange(project.Documents.Where(document => document.FilePath is not null && IsSource(root, document.FilePath))
                .DistinctBy(document => document.FilePath, StringComparer.OrdinalIgnoreCase)
                .Select(document => (document, analysis, selection)));
        }

        var failures = diagnostics.Where(diagnostic => diagnostic.Kind == WorkspaceDiagnosticKind.Failure)
            .Select(diagnostic => diagnostic.Message).Distinct(StringComparer.Ordinal).ToArray();
        if (failures.Length > 0)
            return new Report(scope, 0, [], failures.Append("Restore the selected projects and run radar again.").ToArray());

        var files = new SourceFile?[documents.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, documents.Count),
            new ParallelOptions { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount) }, async (index, cancellation) =>
        {
            var (source, analysis, selection) = documents[index];
            var tree = await source.GetSyntaxTreeAsync(cancellation);
            if (tree is not null && !SourceAnalysis.Generated(tree, cancellation))
                files[index] = analysis.Read(Repository.Relative(root, tree.FilePath), tree, selection.Measure,
                    selection.NeedsStory, configuration.StoryTag);
        });
        return Measurement.Run(new SourceModel(measured, files.OfType<SourceFile>().ToArray(), known), configuration, scope,
            includeClusterEvidence);
    }

    private static bool IsSource(string root, string path)
    {
        var relative = Repository.Relative(root, path);
        return !Path.IsPathRooted(relative) && !relative.StartsWith("../", StringComparison.Ordinal) && !Repository.Generated(relative);
    }

    private static async Task<Solution> OpenSolution(MSBuildWorkspace workspace, string root, ProjectSelection[] projects)
    {
        var folder = Directory.CreateTempSubdirectory("architecture-radar-solution-");
        try
        {
            var path = Path.Combine(folder.FullName, "Sources.slnx");
            Repository.WriteSolution(path, root, projects);
            return await workspace.OpenSolutionAsync(path);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static void Visit(INamespaceSymbol space, HashSet<string> namespaces)
    {
        if (!space.IsGlobalNamespace)
            namespaces.Add(space.ToDisplayString());
        foreach (var child in space.GetNamespaceMembers())
            Visit(child, namespaces);
    }
}
