// @implements agent-session-overview
namespace Xcmd.Infrastructure.SessionInspection.Trace;

internal static class TranscriptPath
{
    internal static bool IsUnixRoot(string value) => IsUnix(Decode(value));
    private static bool IsUnix(string path) => path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal);

    private static string Decode(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Any(char.IsControl))
            return "";
        if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            path = FromFileUri(path);
        }
        path = path.Replace('\\', '/');
        if (path.StartsWith("//?/UNC/", StringComparison.OrdinalIgnoreCase))
            path = "//" + path[8..];
        else if (path.StartsWith("//?/") && path.Length >= 7 && char.IsAsciiLetter(path[4]) && path[5..7] == ":/")
            path = path[4..];
        if (path.StartsWith("//./") || path.StartsWith("//?/") || path.Contains(':') && !HasDrive(path))
            return "";
        return path;
    }

    private static bool HasDrive(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1..3] == ":/" && path.LastIndexOf(':') == 1;

    private static string FromFileUri(string path) =>
        path.StartsWith("file://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(path, UriKind.Absolute, out var file) &&
        file.IsFile && file.Query.Length == 0 && file.Fragment.Length == 0 && file.UserInfo.Length == 0 ? file.LocalPath : "";
}
