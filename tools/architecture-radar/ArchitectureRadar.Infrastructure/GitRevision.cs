// @implements code-health
using System.Diagnostics;
using System.Formats.Tar;
using System.Xml.Linq;
using ArchitectureRadar.Core;

namespace ArchitectureRadar.Infrastructure;

public static class GitRevision
{
    public static async Task<T> Read<T>(string root, string revision, CodeScope scope, Func<string, Task<T>> measure)
    {
        var hash = (await Run(root, "git", ["rev-parse", "--verify", "--end-of-options", revision + "^{commit}"])).Trim();
        var directory = Directory.CreateTempSubdirectory("architecture-radar-");
        try
        {
            var archive = Path.Combine(directory.FullName, "revision.tar");
            await Run(root, "git", ["archive", "--format=tar", "--output", archive, hash]);
            var baseline = Directory.CreateDirectory(Path.Combine(directory.FullName, "source")).FullName;
            TarFile.ExtractToDirectory(archive, baseline, overwriteFiles: false);
            var (projects, _) = Repository.SelectProjects(baseline, scope);
            if (projects.Length > 0)
                await Restore(root, baseline, directory.FullName, projects);
            return await measure(baseline);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task Restore(string root, string baseline, string temporary, ProjectSelection[] projects)
    {
        var config = Path.Combine(baseline, "NuGet.Config");
        var restoreConfig = File.Exists(config) ? new[] { "--configfile", config } : [];
        var packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") ?? PackageFolder(root);
        var packageArgs = string.IsNullOrWhiteSpace(packages) ? [] : new[] { "--packages", Path.GetFullPath(packages, root) };
        var solution = Path.Combine(temporary, "Restore.slnx");
        Repository.WriteSolution(solution, baseline, projects);
        await Run(baseline, "dotnet", ["restore", solution, "-p:Configuration=Release", "-p:NuGetAudit=false",
            .. restoreConfig, .. packageArgs]);
    }

    private static string? PackageFolder(string root)
    {
        var config = Path.Combine(root, "NuGet.Config");
        return File.Exists(config) ? XDocument.Load(config).Root?.Element("config")?.Elements("add")
            .FirstOrDefault(element => string.Equals((string?)element.Attribute("key"), "globalPackagesFolder", StringComparison.OrdinalIgnoreCase))
            ?.Attribute("value")?.Value : null;
    }

    private static async Task<string> Run(string directory, string command, string[] arguments)
    {
        var start = new ProcessStartInfo(command)
        {
            WorkingDirectory = directory,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException($"Could not start {command}.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await stdout;
        var errors = await stderr;
        if (process.ExitCode != 0)
            throw new InvalidDataException($"{command} {arguments[0]} failed: {errors.Trim()} {output.Trim()}".Trim());
        return output;
    }
}
