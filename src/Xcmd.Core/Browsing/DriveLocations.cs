// @implements navigate-panels, restore-workspace
namespace Xcmd.Core.Browsing;

public sealed class DriveLocations
{
    private readonly Dictionary<string, string> driveDirectories = new(StringComparer.OrdinalIgnoreCase);

    public string[] Capture() => driveDirectories.Values.ToArray();
    public string ForDrive(string root) => driveDirectories.GetValueOrDefault(root, root);

    public void Restore(IEnumerable<string> saved, string current)
    {
        driveDirectories.Clear();
        foreach (var path in saved)
            Remember(path);
        Remember(current);
    }

    public void Remember(string path)
    {
        if (!ArchivePath.IsEntry(path) && Path.GetPathRoot(path) is { Length: > 0 } root)
            driveDirectories[root] = path;
    }
}
