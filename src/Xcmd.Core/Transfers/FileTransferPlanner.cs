// @implements transfer-entries
using Xcmd.Core.Browsing;

namespace Xcmd.Core.Transfers;

public sealed record FileTransferIntent(FileOperationKind Kind, FileEntry[] Sources, string SourceDirectory, string DestinationText);

public static class FileTransferPlanner
{
    public static async Task<FileOperationRequest> PlanAsync(IFileOperationStore store, FileTransferIntent intent, CancellationToken cancellationToken)
    {
        var target = ResolveTarget(intent.DestinationText, intent.SourceDirectory);
        var entry = await store.InspectAsync(target, cancellationToken);
        var request = entry?.IsDirectory == true
            ? RequestForDirectory(intent, target)
            : RequestForFileName(intent, target);
        FileOperationRules.ValidateRequest(request);
        return request;
    }

    private static string ResolveTarget(string text, string sourceDirectory)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Enter a destination.");
        return Path.GetFullPath(text.Trim(), sourceDirectory);
    }

    private static FileOperationRequest RequestForDirectory(FileTransferIntent intent, string target)
    {
        var targetDirectory = Path.TrimEndingDirectorySeparator(target);
        var sourceDirectory = Path.TrimEndingDirectorySeparator(intent.SourceDirectory);
        if (targetDirectory.Equals(sourceDirectory, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a different folder, or enter a new name for one item.");
        return new(intent.Kind, intent.Sources, target);
    }

    private static FileOperationRequest RequestForFileName(FileTransferIntent intent, string target)
    {
        if (Path.EndsInDirectorySeparator(intent.DestinationText) || intent.Sources.Length != 1)
            throw new IOException("Choose an existing destination folder.");
        return new(intent.Kind, intent.Sources, Path.GetDirectoryName(target), Path.GetFileName(target));
    }
}
