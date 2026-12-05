// @implements navigate-panels, run-command
namespace Xcmd.Infrastructure;

public static class UserDirectories
{
    public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
}
