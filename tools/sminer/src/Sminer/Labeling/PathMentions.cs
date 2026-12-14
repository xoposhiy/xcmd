// @implements collect-file-action-dataset
using System.Text.RegularExpressions;

namespace Sminer.Labeling;

/// <summary>
/// Finds file paths and file names in call text that resolve to existing files.
/// The search is coarse on purpose: the file check and the content check remove
/// most false finds.
/// </summary>
public static partial class PathMentions
{
    private const int MaxTokens = 20_000;

    public static IReadOnlySet<string> Find(
        string text, string? workingDirectory, string? homeDirectory, Func<string, bool> fileExists)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tried = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var token in Tokens(text).Take(MaxTokens))
        {
            if (!tried.Add(token))
                continue;
            if (Resolve(token, workingDirectory, homeDirectory) is { } path && fileExists(path))
                found.Add(path);
        }
        return found;
    }

    /// <summary>
    /// Finds the accessed files that a relative path in the text names. The path
    /// names a file only when it matches the end of exactly one accessed path. A
    /// name such as <c>README.md</c> that matches many files of a package tree
    /// does not show which file the agent saw. A file with only an open, such as
    /// a directory listing or an existence check, gives way to the one matching
    /// file that the call read, wrote, mapped, or created.
    /// </summary>
    public static IEnumerable<string> FindAccessed(string text, IEnumerable<(string Path, AccessKind Accesses)> accessed)
    {
        var suffixes = Tokens(text).Take(MaxTokens)
            .Select(token => token.Replace('\\', '/'))
            .Select(WithoutCurrentDirectory)
            .Where(token => token.Length > 0 && !Path.IsPathRooted(token))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var matches = new Dictionary<string, Dictionary<string, AccessKind>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, accesses) in accessed)
            foreach (var suffix in Suffixes(path.Replace('\\', '/')).Where(suffixes.Contains))
            {
                if (!matches.TryGetValue(suffix, out var files))
                    matches[suffix] = files = new Dictionary<string, AccessKind>(StringComparer.OrdinalIgnoreCase);
                files[path] = files.GetValueOrDefault(path) | accesses;
            }
        return matches.Values.Select(OnlyMatch).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string? OnlyMatch(Dictionary<string, AccessKind> files)
    {
        if (files.Count == 1)
            return files.Keys.Single();
        var used = files.Where(file => (file.Value & ~AccessKind.Open) != AccessKind.None).ToList();
        return used.Count == 1 ? used[0].Key : null;
    }

    private static string WithoutCurrentDirectory(string token)
    {
        while (token.StartsWith("./", StringComparison.Ordinal))
            token = token[2..];
        return token;
    }

    private static IEnumerable<string> Suffixes(string path)
    {
        for (var separator = path.IndexOf('/'); separator >= 0; separator = path.IndexOf('/', separator + 1))
            yield return path[(separator + 1)..];
    }

    private static IEnumerable<string> Tokens(string text)
    {
        foreach (Match match in QuotedText().Matches(text))
            yield return Clean(match.Groups[1].Value);
        foreach (Match match in PathToken().Matches(text))
            yield return Clean(match.Value);
    }

    private static string Clean(string token)
    {
        token = token.Trim().TrimEnd('.', ',', ';', ':', ')', ']', '}', '\'', '"', '`');
        token = LineSuffix().Replace(token, "");
        return token;
    }

    public static string? Resolve(string token, string? workingDirectory, string? homeDirectory)
    {
        if (token.Length is < 2 or > 400)
            return null;
        if (token.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
            token = Uri.UnescapeDataString(token["file:///".Length..]);

        var unixDrive = UnixDrive().Match(token);
        if (unixDrive.Success)
            token = $"{char.ToUpperInvariant(unixDrive.Groups[1].Value[0])}:/{token[unixDrive.Length..]}";

        if (token.StartsWith("~/") || token.StartsWith("~\\"))
        {
            if (homeDirectory is null)
                return null;
            token = Path.Combine(homeDirectory, token[2..]);
        }

        try
        {
            if (DriveRoot().IsMatch(token))
                return Path.GetFullPath(token);
            if (workingDirectory is null || token.StartsWith('/') || token.StartsWith('\\'))
                return null;
            return Path.GetFullPath(Path.Combine(workingDirectory, token));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"[""'`]([^""'`\r\n<>|*?]{2,400})[""'`]")]
    private static partial Regex QuotedText();

    // Absolute drive paths, Git Bash drive paths, and relative tokens that have
    // a directory separator or a file extension.
    [GeneratedRegex(@"(?:file:///)?[A-Za-z]:[\\/][^\s""'`<>|*?]+|/[a-zA-Z]/[^\s""'`<>|*?:]+|(?<![\w\\/.\-])(?:~|\.{1,2})?[\\/]?(?:[\w.\-+@]+[\\/])*[\w\-+@][\w.\-+@]*(?:\.[A-Za-z0-9_]{1,12}|[\\/][\w.\-+@]+)")]
    private static partial Regex PathToken();

    [GeneratedRegex(@"(?::\d+){1,2}$")]
    private static partial Regex LineSuffix();

    [GeneratedRegex(@"^/([a-zA-Z])/")]
    private static partial Regex UnixDrive();

    [GeneratedRegex(@"^[A-Za-z]:[\\/]")]
    private static partial Regex DriveRoot();
}
