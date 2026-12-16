// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Model;

// Turns paths that a session recorded into absolute paths. Windows paths compare without case.
public sealed class RecordedPaths
{
    public string Root
    {
        get;
    }
    private readonly string? home;
    private readonly bool windows;
    public StringComparer Comparer => windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private readonly StringComparison comparison;

    public RecordedPaths(string root, string? home = null)
    {
        var decodedRoot = Decode(root);
        windows = IsWindows(decodedRoot);
        comparison = windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        Root = Normalize(decodedRoot);
        if (home != null && IsAbsolute(Decode(home)))
            this.home = Normalize(Decode(home));
        WorkingDirectory = Resolve(root, "") ?? "";
    }

    // The root as an absolute path, or an empty string when the root is not absolute.
    internal string WorkingDirectory
    {
        get;
    }

    private static bool Drive(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1..3] == ":/";

    private static string Decode(string value)
    {
        var path = value.Trim().Trim('"', '\'').Replace('\\', '/');
        if (path.StartsWith("file://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(path, UriKind.Absolute, out var uri)
            && uri.IsFile && uri.Query.Length == 0 && uri.Fragment.Length == 0)
        {
            path = Uri.UnescapeDataString(uri.AbsolutePath);
            if (uri.Host.Length > 0)
                path = "//" + uri.Host + "/" + path.TrimStart('/');
            else if (path.StartsWith('/') && Drive(path[1..]))
                path = path[1..];
        }
        if (path.StartsWith("//?/UNC/", StringComparison.OrdinalIgnoreCase))
            return "//" + path[8..];
        return path.StartsWith("//?/") && Drive(path[4..]) ? path[4..] : path;
    }

    private static string Normalize(string path)
    {
        var prefix = GetPrefix(path);
        var parts = NormalizeParts(path[prefix.RemainderStart..], prefix);
        var result = prefix.Value + string.Join('/', parts);
        return result.Length == 0 ? "." : result;
    }

    private readonly record struct PathPrefix(string Value, int ProtectedParts, int RemainderStart);

    private static PathPrefix GetPrefix(string path)
    {
        if (Drive(path))
            return new(path[..3], 0, 3);
        if (path.StartsWith("//"))
            return new("//", 2, 0);
        if (path.StartsWith('/'))
            return new("/", 0, 0);
        if (path.StartsWith("~/") || Regex.IsMatch(path, @"^%\w+%/"))
        {
            var end = path.IndexOf('/') + 1;
            return new(path[..end], 0, end);
        }
        return new("", 0, 0);
    }

    private static List<string> NormalizeParts(string path, PathPrefix prefix)
    {
        var parts = new List<string>();
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
                continue;
            if (part != "..")
                parts.Add(part);
            else if (parts.Count > prefix.ProtectedParts && parts[^1] != "..")
                parts.RemoveAt(parts.Count - 1);
            else if (prefix.Value == "")
                parts.Add(part);
        }
        return parts;
    }

    internal static bool LooksLikeFileOrUri(string path) => LooksLikeFile(path) || path.StartsWith("file:///");

    internal static bool LooksLikeFile(string path)
    {
        if (path.Length == 0 || path.StartsWith('-') || path.StartsWith('$') || path.Contains("://") || path.Contains("...") ||
            path.IndexOfAny(['<', '>', '{', '}', '|', '=', '*', '?', '\r', '\n', '\t']) >= 0)
            return false;
        return Regex.IsMatch(path.Replace('\\', '/').Split('/')[^1], @"^(?:\.[\w-]+|[^/\s][^/]*\.[a-z][\w-]{0,15}|makefile|dockerfile|license|readme)$", RegexOptions.IgnoreCase);
    }

    internal static bool IsAbsolute(string path) => Drive(path) || path.StartsWith('/');
    internal static bool IsWindows(string path) => Drive(path) || path.StartsWith("//");
    internal static string ComparisonKey(string path) => IsWindows(path) ? path.ToUpperInvariant() : path;

    // Returns the absolute path that the value names from the directory, or null when the value is not a file path.
    public string? Resolve(string value, string directory)
    {
        var path = Decode(value);
        path = ExpandHome(path);
        if (windows)
            path = Regex.Replace(path, @"^/(?:cygdrive/|mnt/)?([a-zA-Z])/", "$1:/");
        if (InvalidFileName(path) || IsSwitchOrComment(path))
            return null;
        if (path == "~" || path.StartsWith("~/") || Regex.IsMatch(path, @"^%\w+%(?:/|$)"))
            return null;
        if (!IsAbsolute(path))
        {
            if (!IsAbsolute(directory))
                return null;
            path = directory.TrimEnd('/') + "/" + path;
        }
        return Normalize(path);
    }

    // On Windows, `/c` and `/NFL` are command switches. A network path `//server/share/...` has at least two names,
    // so `//console.log` is a code comment.
    private bool IsSwitchOrComment(string path) =>
        windows && Regex.IsMatch(path, @"^/[^/]*$") || Regex.IsMatch(path, @"^//[^/]*/?$");

    private string ExpandHome(string path)
    {
        if (windows && path.StartsWith("%USERPROFILE%/", StringComparison.OrdinalIgnoreCase))
            path = "~" + path[13..];
        if (path == "~")
            return home ?? "~";
        if (path.StartsWith("~/") && home != null)
            path = home + path[1..];
        return path;
    }

    private static bool InvalidFileName(string path) => path.Length == 0 || path.Any(char.IsControl) || path.IndexOfAny(['*', '?', '|', '<', '>', '$', '"']) >= 0 ||
            path.Contains('…') || path.Contains("[...]") || path[(Drive(path) ? 2 : 0)..].Contains(':');

    internal RecognizedFile? ToRecognizedFile(string? value, FileAction? action, string? directory = null) =>
        value != null && Resolve(value, directory ?? WorkingDirectory) is { } path ? new(path, action) : null;

    // Returns the path relative to the root, or the absolute path when the file is outside the root.
    public string? MakeRelativeToRoot(string value, string directory)
    {
        var path = Resolve(value, directory);
        if (path == null)
            return null;
        var prefix = Root.TrimEnd('/') + "/";
        return path.StartsWith(prefix, comparison) ? path[prefix.Length..] : path;
    }
}
