// @tests collect-file-action-dataset, benchmark-file-action-recognition
using System.Diagnostics;
using Sminer.Dataset;
using Sminer.Tests.Infrastructure;

namespace Sminer.Tests;

public class GitStatusTests
{
    [Fact]
    public void Files_get_the_state_that_git_gives_them()
    {
        using var directory = new TemporaryDirectory();
        var tracked = directory.File(@"repo\src\Program.cs", "class Program {}");
        directory.File(@"repo\.gitignore", "bin/\n");
        Git(directory.Path("repo"), "init", "-q");
        Git(directory.Path("repo"), "add", ".");
        var untracked = directory.File(@"repo\src\New File.cs", "class New {}");
        var ignored = directory.File(@"repo\bin\app.dll", "binary");
        var ignoredAlias = ignored.Replace('\\', '/');
        var outside = directory.File(@"notes.txt", "notes");

        var states = GitStatus.Classify([tracked, untracked, ignored, ignoredAlias, outside]);

        Assert.Equal(
            [GitState.Tracked, GitState.Untracked, GitState.Ignored, GitState.Ignored, GitState.Outside],
            [states[tracked], states[untracked], states[ignored], states[ignoredAlias], states[outside]]);
    }

    private static void Git(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
