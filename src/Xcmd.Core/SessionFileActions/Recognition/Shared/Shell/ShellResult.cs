// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

// What one shell result proves about the reads and writes of its commands.
internal sealed class ShellResult(ToolResult? result, List<ShellCommand> commands)
{
    private static readonly Regex Ansi = new(@"\x1b\[[\d;]*m");
    private static readonly Regex Missing = new("cannot find|does not exist|no such file|not found|cannot open",
        RegexOptions.IgnoreCase);
    private static readonly Regex Diagnostic = new(
        @"(?m)^\s*[\w-]+:[ \t]*\r?\n[ \t]*Line[ \t]*\|");
    private static readonly Regex PowerShellDiagnostic = new(
        @"\A\s*(?<source>[\w-]+):[ \t]*\r?\n[ \t]*Line[ \t]*\|[ \t]*\r?\n[ \t]*\d+[ \t]*\|[^\r\n]*" +
        @"(?:\r?\n[ \t]*(?:\d+[ \t]*)?\|[^\r\n]*)+\s*\z");
    private static readonly Regex NumberedMatchLine = new(@"^(?:[^:]+:)?\d+[:-]");
    private static readonly Regex Clipping = new(
        @"(?i)^(?:\[\.\.\.\]|…|\.{3}[ \t]*$|\.{3}\s*\d+\s+(?:tokens|lines) (?:truncated|omitted)\b|(?:\[\s*)?output (?:was )?(?:truncated|clipped)\b)");
    private readonly string? gitRootLine = GitRootLine.Find(commands, result?.Output ?? "");
    private readonly bool clipped = result?.Truncated == true || ContainsClipping(result?.Output ?? "");
    private readonly bool powerShellDiagnostic = result is { Status: ToolStatus.Failed, Output: { } output } &&
        PowerShellDiagnostic.IsMatch(Ansi.Replace(output, ""));

    internal string Output => result?.Output ?? "";
    internal bool Failed => result?.Status == ToolStatus.Failed;
    internal bool DiagnosticOnly => ParserError || powerShellDiagnostic;
    internal bool Complete => result?.Status == ToolStatus.Succeeded && !clipped;
    private bool ParserError => result?.Status != ToolStatus.Succeeded &&
        Regex.IsMatch(Output, @"(?im)^\s*(?:\x1b\[[\d;]*m)*ParserError:");

    internal FileAction? Read(ShellCommand operation, string file, bool wholeFile)
    {
        if (BlocksRead(operation, file)) return null;
        var content = DeliversFileContent(operation);
        if (!content && Failed) return null;
        return wholeFile && DeliversWholeFile(operation, content) ? FileAction.ReadFull : FileAction.ReadPart;
    }

    internal FileAction? Write(FileAction kind) => Failed || ParserError ? null : kind;

    private bool BlocksRead(ShellCommand operation, string file) =>
        DiagnosticOnly || ShellPipes.Sink(commands, operation) || result?.Status != ToolStatus.Succeeded && ReportedMissing(file);

    private bool DeliversWholeFile(ShellCommand operation, bool content)
    {
        if (clipped || operation.Separator == "|") return false;
        var emptyFile = Complete && result?.Output == "" && commands.Count == 1;
        if (!content && !emptyFile) return false;
        return Complete || Failed && FailsAfter(operation);
    }

    private static bool ContainsClipping(string output)
    {
        string? fence = null;
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd();
            var text = line.TrimStart();
            if (fence != null)
            {
                if (text.StartsWith(fence, StringComparison.Ordinal)) fence = null;
            }
            else if (text.StartsWith("```") || text.StartsWith("~~~")) fence = text[..3];
            else if (Clipping.IsMatch(line)) return true;
        }
        return false;
    }

    private bool DeliversFileContent(ShellCommand operation)
    {
        if (DiagnosticOnly || ShellPipes.Sink(commands, operation)) return false;
        var beforeError = Diagnostic.Match(Output) is { Success: true } match && Failed ? Output[..match.Index] : Output;
        return beforeError.Split('\n').Any(line => IsFileContentLine(line.Trim(), operation));
    }

    private bool IsFileContentLine(string value, ShellCommand operation)
    {
        if (!ShellSyntax.Visible(value) || Clipping.IsMatch(value) || value == gitRootLine) return false;
        if (Failed && Missing.IsMatch(value) && value.Contains(':')) return false;
        if (commands.Any(c => c.Is("echo", "write-output", "printf") && c.Args.Contains(value))) return false;
        return !commands.Any(c => PrintsNumberedMatches(c) && c != operation && NumberedMatchLine.IsMatch(value));
    }

    private static bool PrintsNumberedMatches(ShellCommand c) => c.Is("rg", "grep", "select-string", "sls");

    private bool FailsAfter(ShellCommand operation)
    {
        var after = commands.Skip(commands.IndexOf(operation) + 1);
        return after.Any(c => c.Is("write-error", "throw", "exit", "false") ||
            Regex.IsMatch(Output, @"(?im)^(?:[^:\r\n]*:\s*)?" + Regex.Escape(c.Name) + ":"));
    }

    private bool ReportedMissing(string file)
    {
        var name = file.Replace('\\', '/').Split('/')[^1];
        return Output.Replace('\\', '/').Split('\n').Any(line => Missing.IsMatch(line) &&
            line.Contains(name, StringComparison.OrdinalIgnoreCase));
    }
}
