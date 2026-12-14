// @tests quality-checks
using System.Diagnostics;

namespace UiChecks.Tests;

internal sealed class CompilerFixture : IDisposable
{
    private readonly string root = FindRoot();
    public string Folder
    {
        get;
    }
    private bool passed;

    public CompilerFixture()
    {
        Folder = Path.Combine(root, "artifacts", "architecture", "analyzers", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
    }

    public async Task Initialize()
    {
        var policy = await File.ReadAllTextAsync(Path.Combine(root, ".editorconfig"));
        await File.WriteAllTextAsync(Path.Combine(Folder, ".editorconfig"), policy.Replace("[src/**/*.cs]", "[*.cs]", StringComparison.Ordinal));
        var project = Path.Combine(Folder, "Xcmd.Core.csproj");
        await File.WriteAllTextAsync(project, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        File.Copy(Path.Combine(root, "src", "Xcmd.Core", "packages.lock.json"), Path.Combine(Folder, "packages.lock.json"));
        var restore = await Run("restore", project, "--configfile", Path.Combine(root, "NuGet.Config"), "--locked-mode", "--disable-parallel");
        if (restore.ExitCode != 0)
            throw new InvalidOperationException(restore.Output);
    }

    public Task Write(string name, string source) => File.WriteAllTextAsync(Path.Combine(Folder, name + ".cs"), source);

    public Task<(int ExitCode, string Output)> Build() =>
        Run("build", "-c", "Release", "--no-restore", "-m:1", "-p:UseSharedCompilation=false", "-v:minimal");

    public void Complete() => passed = true;

    public void Dispose()
    {
        if (passed)
            Directory.Delete(Folder, recursive: true);
    }

    private async Task<(int ExitCode, string Output)> Run(params string[] arguments)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = Folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("The analyzer fixture could not start dotnet.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException) { process.Kill(entireProcessTree: true); throw; }
        return (process.ExitCode, await stdout + await stderr);
    }

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Xcmd.slnx")))
                return folder.FullName;
        }
        throw new DirectoryNotFoundException("Could not find Xcmd.slnx above the test output.");
    }
}
