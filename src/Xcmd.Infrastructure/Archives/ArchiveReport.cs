// @implements inspect-archives
using System.Text;
using Xcmd.Core.Browsing;

namespace Xcmd.Infrastructure.Archives;

internal static class ArchiveReport
{
    public static string Format(string path, ArchiveCatalog catalog)
    {
        var files = catalog.Items.Where(item => !item.Directory).ToArray();
        var text = new StringBuilder($"Archive: {ArchivePath.Display(path)}\nFormat: {catalog.Format}\nArchive size: {catalog.Length:N0} bytes\n" +
            $"Files: {files.Length:N0}\nExplicit folders: {catalog.Items.Count(item => item.Directory):N0}\nUnpacked size: {files.Sum(item => item.Size):N0} bytes\n" +
            $"Solid: {catalog.Solid}\nComplete: {catalog.Complete}\nEncrypted entries: {files.Count(item => item.Encrypted):N0}\n" +
            $"Compression: {string.Join(", ", files.Select(item => item.Compression).Distinct())}\n\nContents\n\n");
        foreach (var item in catalog.Items)
            text.AppendLine($"{item.Name}{(item.Directory ? "/" : "")}\t{(item.Directory ? "<DIR>" : $"{item.Size:N0} bytes; packed {item.PackedSize:N0}")}\t{item.Modified:yyyy-MM-dd HH:mm:ss}{(item.Encrypted ? " [encrypted]" : "")}{(item.Link ? " [link]" : "")}");
        return text.ToString();
    }
}
