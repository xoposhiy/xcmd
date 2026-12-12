// @implements navigate-panels, run-command
namespace Xcmd.Infrastructure.LocalFiles;

public static class UserDirectories
{
    public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
}
