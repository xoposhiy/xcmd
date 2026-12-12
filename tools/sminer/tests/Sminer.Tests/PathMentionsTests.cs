// @tests collect-file-action-dataset
using Sminer.Labeling;
using static Sminer.Tests.Infrastructure.Calls;

namespace Sminer.Tests;

public class PathMentionsTests
{
    private static readonly HashSet<string> ExistingFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        InRepo("README.md"),
        InRepo(@"docs\setup guide.md"),
        InRepo(@"src\Program.cs"),
        @"C:\Users\me\notes.txt",
        InRepo("Makefile"),
    };

    private static string[] Find(string text) =>
        [.. PathMentions.Find(text, Repo, @"C:\Users\me", ExistingFiles.Contains).Order()];

    [Fact]
    public void Relative_paths_resolve_against_the_working_directory() =>
        Assert.Equal([InRepo("README.md"), InRepo(@"src\Program.cs")], Find("cat README.md ./src/Program.cs"));

    [Fact]
    public void Absolute_git_bash_and_file_uri_paths_are_found() =>
        Assert.Equal([InRepo("README.md"), InRepo(@"src\Program.cs")],
            Find(@"C:\repo\README.md and /c/repo/src/Program.cs and file:///C:/repo/README.md"));

    [Fact]
    public void Line_suffixes_and_punctuation_are_removed() =>
        Assert.Equal([InRepo(@"src\Program.cs")], Find("See src/Program.cs:12:5, then (src/Program.cs)."));

    [Fact]
    public void Quoted_paths_can_contain_spaces() =>
        Assert.Equal([InRepo(@"docs\setup guide.md")], Find("cat \"docs/setup guide.md\""));

    [Fact]
    public void Home_paths_resolve_against_the_home_directory() =>
        Assert.Equal([@"C:\Users\me\notes.txt"], Find("cat ~/notes.txt"));

    [Fact]
    public void Missing_files_are_skipped() =>
        Assert.Empty(Find("cat missing.md docs/none.txt"));

    [Theory]
    [InlineData("race-game/.vscode/settings.json")]
    [InlineData(@"./RACE-GAME\.vscode\settings.json:12")]
    [InlineData("settings.json")]
    public void Relative_suffixes_match_accessed_paths_by_whole_components(string mention)
    {
        const string accessed = @"C:\games\race-game\.vscode\settings.json";
        Assert.Equal([accessed], PathMentions.FindAccessed($"cat {mention}",
            [accessed, @"C:\games\race-game\.vscode\old-settings.json"]));
    }

    [Theory]
    [InlineData("other/.vscode/settings.json")]
    [InlineData("game/.vscode/settings.json")]
    [InlineData("D:/games/race-game/.vscode/settings.json")]
    public void Suffix_matching_preserves_the_directories_in_the_mention(string mention) =>
        Assert.Empty(PathMentions.FindAccessed($"cat {mention}", [@"C:\games\race-game\.vscode\settings.json"]));
}
