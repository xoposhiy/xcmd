// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

public sealed class RecordedPaths
{
    public string Root { get; }
    public string? Home { get; private set; }
    private readonly bool windows;
    public StringComparer Comparer => windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private readonly StringComparison comparison;

    public RecordedPaths(string root, string? home = null)
    {
        root = Decode(root);
        windows = Drive(root) || root.StartsWith("//");
        comparison = windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        Root = Normalize(root);
        if (home != null) SetHome(home);
    }

    private static bool Drive(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1..3] == ":/";

    private static string Decode(string value)
    {
        var path = value.Trim().Trim('"', '\'').Replace('\\', '/');
        if (path.StartsWith("file://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(path, UriKind.Absolute, out var uri)
            && uri.IsFile && uri.Query.Length == 0 && uri.Fragment.Length == 0)
        {
            path = Uri.UnescapeDataString(uri.AbsolutePath);
            if (uri.Host.Length > 0) path = "//" + uri.Host + "/" + path.TrimStart('/');
            else if (path.StartsWith('/') && Drive(path[1..])) path = path[1..];
        }
        if (path.StartsWith("//?/UNC/", StringComparison.OrdinalIgnoreCase)) return "//" + path[8..];
        return path.StartsWith("//?/") && Drive(path[4..]) ? path[4..] : path;
    }

    private static string Normalize(string path)
    {
        var prefix = "";
        var protectedParts = 0;
        if (Drive(path)) { prefix = path[..3]; path = path[3..]; }
        else if (path.StartsWith("//")) { prefix = "//"; protectedParts = 2; }
        else if (path.StartsWith('/')) prefix = "/";
        else if (path.StartsWith("~/") || Regex.IsMatch(path, @"^%\w+%/"))
        {
            var end = path.IndexOf('/') + 1;
            prefix = path[..end];
            path = path[end..];
        }
        var parts = new List<string>();
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part != "..") parts.Add(part);
            else if (parts.Count > protectedParts && parts[^1] != "..") parts.RemoveAt(parts.Count - 1);
            else if (prefix == "") parts.Add(part);
        }
        var result = prefix + string.Join('/', parts);
        return result.Length == 0 ? "." : result;
    }

    public void SetHome(string value)
    {
        var path = Decode(value);
        if (Home == null && (Drive(path) || path.StartsWith('/'))) Home = Normalize(path);
    }

    public string? Absolute(string value, string directory)
    {
        var path = Decode(value);
        path = ExpandHome(path);
        if (windows) path = Regex.Replace(path, @"^/(?:cygdrive/|mnt/)?([a-zA-Z])/", "$1:/");
        if (InvalidFileName(path)) return null;
        if (path == "~") return path;
        if (!Drive(path) && !path.StartsWith('/') && !path.StartsWith("~/") && !Regex.IsMatch(path, @"^%\w+%/"))
            path = directory.TrimEnd('/') + "/" + path;
        return Normalize(path);
    }

    private string ExpandHome(string path)
    {
        if (windows && path.StartsWith("%USERPROFILE%/", StringComparison.OrdinalIgnoreCase)) path = "~" + path[13..];
        if (path == "~") return Home ?? "~";
        if (path.StartsWith("~/") && Home != null) path = Home + path[1..];
        return path;
    }

    private static bool InvalidFileName(string path) => path.Length == 0 || path.Any(char.IsControl) || path.IndexOfAny(['*', '?', '|', '<', '>', '$', '"']) >= 0 ||
            path.Contains('…') || path.Contains("[...]") || path[(Drive(path) ? 2 : 0)..].Contains(':');

    public string? File(string value, string directory)
    {
        var path = Absolute(value, directory);
        if (path == null || Comparer.Equals(path, Root) || path == ".") return null;
        var prefix = Root.TrimEnd('/') + "/";
        return path.StartsWith(prefix, comparison) ? path[prefix.Length..] : path;
    }

    public string GitDirectory(string cwd, string header, IReadOnlyList<string> args, string? knownRoot)
    {
        if (args.Contains("--relative")) return cwd;
        if (knownRoot != null) return knownRoot;
        // A literal pathspec and a diff header describe the same file from two different bases.
        foreach (var operand in args.Where(arg => !arg.StartsWith('-')))
        {
            var full = Absolute(operand, cwd);
            if (full != null && full.EndsWith("/" + header, comparison))
                return Normalize(full[..^header.Length]);
        }
        return Comparer.Equals(cwd, Root) || cwd.StartsWith(Root.TrimEnd('/') + "/", comparison) ? Root : cwd;
    }
}
