// @implements see-repository-state
using Xcmd.Desktop.Workspace.Git;

namespace Xcmd.Desktop.Workspace;

internal static class WorkspaceGitActions
{
    public static void Attach(WorkspaceGitActionOptions options) =>
        Xcmd.Desktop.Workspace.Git.WorkspaceGitActions.Attach(options);
}
