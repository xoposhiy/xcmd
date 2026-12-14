// @implements transfer-entries, extract-entries, create-archive, file-system-access
using Xcmd.Core.Browsing;

namespace Xcmd.Core.Transfers;

public static class FileOperationRules
{
    public static void ValidateDirectory(FileEntry? entry)
    {
        if (entry == null || !entry.IsDirectory)
            throw new IOException("The destination directory is unavailable.");
        if (entry.IsLink)
            throw new IOException("Writing through links or junctions is not supported.");
    }

    public static void ValidateRequest(FileOperationRequest request)
    {
        if (request.Kind != FileOperationKind.Copy)
            foreach (var source in request.Sources)
                ArchivePath.RequireWritable(source.FullPath);
        if (request.Destination != null)
            ArchivePath.RequireWritable(request.Destination);
        if (request.Kind is FileOperationKind.Recycle or FileOperationKind.Delete)
            return;
        if (request.Destination == null)
            throw new ArgumentException("Choose a destination folder.");
        if (request.NewName != null && PanelRules.ValidateName(request.NewName) is { } error)
            throw new ArgumentException(error);
        if (request.Kind == FileOperationKind.CreateZip && (request.Sources.Length == 0 || request.NewName == null))
            throw new ArgumentException("Select files and choose a name for the ZIP archive.");
        foreach (var source in request.Sources)
            ValidateTarget(source, Path.Combine(request.Destination, request.NewName ?? source.Name));
    }

    public static void ValidateTarget(FileEntry source, string destination)
    {
        var from = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source.FullPath));
        var to = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        if (from.Equals(to, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a different name or folder. An item cannot be copied or moved onto itself.");
        if (source.IsDirectory && to.StartsWith(from + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("A folder cannot be copied or moved into itself.");
    }
}
