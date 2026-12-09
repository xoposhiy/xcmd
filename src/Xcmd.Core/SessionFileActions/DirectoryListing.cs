// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

internal sealed class DirectoryListing(RecordedPaths paths, ShellCommand[] lists, ShellCommand? fileList, bool hasGit, string directory, FileEvidence evidence)
{
    private static readonly Regex LongListing = new(@"^([-dl])[rwxstST-]{9}[+@.]?\s+\d+\s+\S+\s+\S+\s+\d+\s+\S+\s+\d+\s+\S+\s+(.+)$");
    private string? header;
    private bool table;
    private readonly List<string> names = [];

    private void Add(string path, FileAction action, string? cwd) => evidence.Record(path, action, cwd: cwd);
    internal void BlankLine() => header = null;

    internal void Inspect(string line, bool onlyCommand)
    {
        var name = line.Trim();
        var longEntry = LongListing.Match(line);
        var list = lists.FirstOrDefault(c => longEntry.Success == c.Args.Any(a => a.StartsWith('-') && a.Contains('l'))) ?? lists.FirstOrDefault();
        var baseDirForLine = list?.Directory ?? fileList?.Directory ?? directory;
        if (list?.Args.FirstOrDefault(IsDirectoryOperand) is { } operand)
            baseDirForLine = paths.Absolute(operand, baseDirForLine) ?? baseDirForLine;
        if (lists.Length != 0 && name.StartsWith("Directory:", StringComparison.OrdinalIgnoreCase)) { header = name[10..].Trim(); return; }
        if (lists.Length != 0 && Regex.IsMatch(name, @"^[\w./\\-]+:$")) { header = paths.Absolute(name[..^1], list!.Directory); return; }
        if (longEntry.Success && list != null)
        {
            var entry = longEntry.Groups[2].Value.Split(" -> ")[0].TrimEnd('*', '/');
            names.Add(entry);
            if (longEntry.Groups[1].Value != "d") Add(entry, FileAction.Locate, header ?? baseDirForLine);
            return;
        }
        if (Regex.IsMatch(name, @"^Name\s+Length$", RegexOptions.IgnoreCase)) { table = true; return; }
        if (table && lists.Length > 0 && Regex.Match(line, @"^\s*(.+?)\s+\d+\s*$") is { Success: true } cell)
        { Add(cell.Groups[1].Value, FileAction.Locate, header ?? baseDirForLine); return; }
        if (hasGit && Regex.Match(line, @"^\s*(.*?)\s+\|\s+\d+\s") is { Success: true } stat) name = stat.Groups[1].Value.Trim();
        PlainName(name, onlyCommand, baseDirForLine);
    }

    private static bool IsDirectoryOperand(string arg) => !arg.StartsWith('-') && !ShellSyntax.FileLike(arg) && !arg.Contains('*') && !arg.StartsWith('$');

    private void PlainName(string name, bool onlyCommand, string baseDirForLine)
    {
        if (name.EndsWith('/') || name.EndsWith('\\') || name.Contains("...") || name.StartsWith("warning:") || name.StartsWith("diff --")) return;
        if (fileList != null && onlyCommand && Regex.IsMatch(name, @"^[\w./\\-]+$"))
        { Add(name, FileAction.Locate, fileList.Directory); return; }
        if (lists.Length > 0) name = name.TrimEnd('*');
        var withoutDrive = Regex.Replace(name, @"^[A-Za-z]:", "");
        if (ShellSyntax.FileLike(name) && !Regex.IsMatch(withoutDrive, """[\t:"'{}()\[\]#;=]| \| | \.\.\. """) &&
            (!name.Contains(' ') || name.Replace('\\', '/').Contains('/') && !name.Contains("  ")))
            Add(name, FileAction.Locate, header ?? (fileList?.Directory ?? baseDirForLine));
    }
    internal void Finish(FileActionCall call, string[] lines)
    {
        var simpleListing = lists.Length == 1 && Regex.IsMatch(call.Command, @"^\s*ls -(?=[laR]*l)(?=[laR]*a)[laR]+(?:\s*\|\s*head -(\d+))?\s*$");
        var cap = Regex.Match(call.Command, @"\bhead -(\d+)");
        if (simpleListing && names.Contains(".") && names.Contains("..") && (!cap.Success || lines.Length < int.Parse(cap.Groups[1].Value)) &&
            !lines.Any(l => l.Trim().Length != 0 && !LongListing.IsMatch(l) && !Regex.IsMatch(l.Trim(), @"^total \d+$|^\.:$")))
            evidence.Items.Add(new(paths.File(".", evidence.Directory) ?? ".", 0, Life.Listing, string.Join('\n', names)));
    }
}
