// @implements browse-agentic-skills
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Xcmd.Infrastructure.AgentSkills;

internal sealed class SkillScan(CancellationToken token)
{
    internal int UnreadableLocations
    {
        get; private set;
    }

    internal IEnumerable<string> SkillFiles(string directory, bool isRoot = false)
    {
        token.ThrowIfCancellationRequested();
        var definition = Path.Combine(directory, "SKILL.md");
        if (File.Exists(definition))
        {
            yield return definition;
            yield break;
        }
        if (!isRoot && Read(() => IsLink(directory), true))
            yield break;
        foreach (var child in Directories(directory))
        {
            foreach (var file in SkillFiles(child))
                yield return file;
        }
    }

    internal string[] Directories(string directory) => Read(() => Directory.GetDirectories(directory), []);

    internal string? DefinitionFingerprint(string definition) => Read(() => Convert.ToHexString(HashFile(definition)), null);

    internal string? PackageFingerprint(string definition) => Read(() =>
    {
        var directory = Path.GetDirectoryName(definition)!;
        using var fingerprint = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in PackageFiles(directory).Order(StringComparer.Ordinal))
        {
            fingerprint.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(directory, file) + "\0"));
            fingerprint.AppendData(HashFile(file));
        }
        return Convert.ToHexString(fingerprint.GetHashAndReset());
    }, null);

    private byte[] HashFile(string file)
    {
        token.ThrowIfCancellationRequested();
        using var stream = File.OpenRead(file);
        return SHA256.HashData(stream);
    }

    private IEnumerable<string> PackageFiles(string directory)
    {
        token.ThrowIfCancellationRequested();
        foreach (var file in Directory.EnumerateFiles(directory))
            yield return file;
        foreach (var child in Directory.EnumerateDirectories(directory))
        {
            if (Path.GetFileName(child) == ".git")
                continue;
            // A linked resource tree can point back into the package or outside it.
            if (IsLink(child))
                throw new IOException("The skill contains a linked resource folder.");
            foreach (var file in PackageFiles(child))
                yield return file;
        }
    }

    private static bool IsLink(string directory) => (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0;

    internal T Read<T>(Func<T> read, T fallback)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            return read();
        }
        catch (DirectoryNotFoundException) { return fallback; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            UnreadableLocations++;
            return fallback;
        }
    }
}
