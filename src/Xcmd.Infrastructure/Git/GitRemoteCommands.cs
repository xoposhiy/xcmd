// @implements sync-repository
namespace Xcmd.Infrastructure.Git;

public enum GitRemoteCommand
{
    Push, Pull, PullWithRebase, PullWithMerge
}

public static class GitRemoteCommands
{
    public static Task RunAsync(string repository, GitRemoteCommand command) =>
        GitHistoryProcess.RunAsync(new(repository, Arguments(command), TimeoutSeconds: 120), Stream.Null, CancellationToken.None);

    private static string[] Arguments(GitRemoteCommand command) => command switch
    {
        GitRemoteCommand.Push => ["push"],
        GitRemoteCommand.Pull => ["pull", "--ff-only"],
        GitRemoteCommand.PullWithRebase => ["pull", "--rebase"],
        GitRemoteCommand.PullWithMerge => ["pull", "--no-rebase", "--ff", "--no-edit"],
        _ => throw new ArgumentOutOfRangeException(nameof(command))
    };
}
