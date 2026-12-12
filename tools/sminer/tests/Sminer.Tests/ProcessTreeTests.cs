// @tests collect-file-action-dataset
using Sminer.Collection;

namespace Sminer.Tests;

public class ProcessTreeTests
{
    private static ProcessTree Tree()
    {
        var tree = new ProcessTree();
        tree.Add(10, 1, "WindowsTerminal.exe");
        tree.Add(20, 10, "claude.exe");
        tree.Add(30, 20, "bash.exe");
        tree.Add(40, 30, "sminer.exe");
        tree.Add(50, 20, "pwsh.exe");
        tree.Add(60, 50, "rg.exe");
        return tree;
    }

    [Fact]
    public void Agent_of_a_hook_is_the_nearest_ancestor_that_is_not_a_shell() =>
        Assert.Equal(20, Tree().AgentOf(40));

    [Fact]
    public void Tool_processes_belong_to_their_agent() =>
        Assert.Equal(20, Tree().RootOf(60, new HashSet<int> { 20 }));

    [Fact]
    public void Other_processes_belong_to_no_agent() =>
        Assert.Null(Tree().RootOf(10, new HashSet<int> { 20 }));
}
