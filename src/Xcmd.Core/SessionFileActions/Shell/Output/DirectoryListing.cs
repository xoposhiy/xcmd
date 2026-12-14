// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Output;

// Lines that ls, dir, Get-ChildItem, find, git ls-files or a file list search print, one file per line.
internal sealed class DirectoryListing(RecordedPaths paths, ShellCommand[] lists, ShellCommand? fileList, string directory)
{
    private static readonly Regex LongListing = new(@"^([-dl])[rwxstST-]{9}[+@.]?\s+\d+\s+\S+\s+\S+\s+\d+\s+\S+\s+\d+\s+\S+\s+(.+)$");
    private string? header;
    private bool table;

    // A blank line ends the block of the current directory header.
    public void EndBlock() => header = null;

    // A listing names a file but does not show that the call read or wrote the file.
    public List<RecognizedFile> RecognizeLine(string line, bool onlyCommand)
    {
        var name = line.Trim();
        var longEntry = LongListing.Match(line);
        var list = lists.FirstOrDefault(c => longEntry.Success == c.Args.Any(a => a.StartsWith('-') && a.Contains('l'))) ?? lists.FirstOrDefault();
        var baseDirForLine = list?.Directory ?? fileList?.Directory ?? directory;
        if (list?.Args.FirstOrDefault(IsDirectoryOperand) is { } operand)
            baseDirForLine = paths.Resolve(operand, baseDirForLine) ?? baseDirForLine;
        if (lists.Length != 0 && name.StartsWith("Directory:", StringComparison.OrdinalIgnoreCase))
        {
            header = name[10..].Trim();
            return [];
        }
        if (lists.Length != 0 && Regex.IsMatch(name, @"^[\w./\\-]+:$"))
        {
            header = paths.Resolve(name[..^1], list!.Directory);
            return [];
        }
        if (longEntry.Success && list != null)
        {
            var entry = longEntry.Groups[2].Value.Split(" -> ")[0].TrimEnd('*', '/');
            return longEntry.Groups[1].Value != "d" ? Mention(entry, header ?? baseDirForLine) : [];
        }
        if (Regex.IsMatch(name, @"^Name\s+Length$", RegexOptions.IgnoreCase))
        {
            table = true;
            return [];
        }
        if (table && lists.Length > 0 && Regex.Match(line, @"^\s*(.+?)\s+\d+\s*$") is { Success: true } cell)
            return Mention(cell.Groups[1].Value, header ?? baseDirForLine);
        return RecognizePlainName(name, onlyCommand, baseDirForLine);
    }

    private List<RecognizedFile> Mention(string path, string directory) =>
        paths.ToRecognizedFile(path.Trim(), null, directory) is { } file ? [file] : [];

    private static bool IsDirectoryOperand(string arg) => !arg.StartsWith('-') && !RecordedPaths.LooksLikeFile(arg) && !arg.Contains('*') && !arg.StartsWith('$');

    private List<RecognizedFile> RecognizePlainName(string name, bool onlyCommand, string baseDirForLine)
    {
        if (name.EndsWith('/') || name.EndsWith('\\') || name.Contains("...") || name.StartsWith("warning:") || name.StartsWith("diff --"))
            return [];
        if (fileList != null && onlyCommand && Regex.IsMatch(name, @"^[\w./\\-]+$"))
            return Mention(name, fileList.Directory);
        if (lists.Length > 0)
            name = name.TrimEnd('*');
        return IsFileName(name) ? Mention(name, header ?? (fileList?.Directory ?? baseDirForLine)) : [];
    }

    // Table cells, messages and column-aligned text are not file names.
    private static bool IsFileName(string name)
    {
        var withoutDrive = Regex.Replace(name, @"^[A-Za-z]:", "");
        return RecordedPaths.LooksLikeFile(name) && !Regex.IsMatch(withoutDrive, """[\t:"'{}()\[\]#;=]| \| | \.\.\. """) &&
            (!name.Contains(' ') || name.Replace('\\', '/').Contains('/') && !name.Contains("  "));
    }
}
