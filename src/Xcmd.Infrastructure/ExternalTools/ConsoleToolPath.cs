// @implements external-launch
namespace Xcmd.Infrastructure.ExternalTools;

internal static class ConsoleToolPath
{
    internal static string? Find(params string[] names)
    {
        var folders = new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin") }
            .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator));
        return folders.Where(folder => !string.IsNullOrWhiteSpace(folder))
            .SelectMany(folder => names.Select(name => Path.Combine(folder.Trim('"'), name)))
            .FirstOrDefault(File.Exists);
    }
}
