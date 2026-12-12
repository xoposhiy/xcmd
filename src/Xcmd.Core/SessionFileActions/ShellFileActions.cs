// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions;

internal sealed class ShellFileActions
{
    private readonly ShellInput input;
    internal List<ShellCommand> Commands { get; }
    internal ShellResult Result { get; }

    internal ShellFileActions(ShellInput input, ToolResult? result, RecordedPaths paths, string directory)
    {
        this.input = input;
        Commands = ShellSyntax.Parse(input.Command, directory, paths);
        Result = new(result, Commands);
    }

    internal static void ObserveCommands(Recognition evidence)
    {
        if (evidence.Shell is not { } shell) return;
        var variables = new PowerShellPaths();
        foreach (var command in shell.Commands)
        {
            variables.Bind(command, shell.Result, evidence);
            new CommandOperands(command, shell.Result, evidence).Observe(variables);
        }
        if (shell.input.Shell is null or ShellKind.PowerShell)
            variables.ScanScript(shell.input, shell.Result, evidence);
    }

    internal static void ObserveScripts(Recognition evidence)
    {
        if (evidence.Shell is not { } shell) return;
        EmbeddedScripts.ObserveCommands(shell.Commands, shell.Result, evidence);
        EmbeddedScripts.ObserveLoops(shell.input, shell.Result, evidence);
        ShellLoopReads.Observe(shell.input, shell.Result, evidence);
    }

    internal static void ObserveOutput(Recognition evidence)
    {
        if (evidence.Shell is not { } shell || shell.Result.DiagnosticOnly) return;
        new ShellOutput(evidence.Paths, shell.Commands, shell.Result.Output).Observe(evidence);
    }
}

internal sealed class ShellResult(ToolResult? result, List<ShellCommand> commands)
{
    private readonly string? gitRootLine = GitFileEvidence.RootLine(commands, result?.Output ?? "");
    private static readonly Regex Missing = new("cannot find|does not exist|no such file|not found|cannot open",
        RegexOptions.IgnoreCase);
    private static readonly Regex Diagnostic = new(
        @"(?m)^\s*[\w-]+:[ \t]*\r?\n[ \t]*Line[ \t]*\|");
    private static readonly Regex RedirectOutput = new(@"^(?:1)?>+?$");
    private readonly bool clipped = result?.Truncated == true || ContainsClipping(result?.Output ?? "");
    private readonly bool powerShellDiagnostic = result is { Status: ToolStatus.Failed, Output: { } output } &&
        ShellOutput.PowerShellDiagnosticSource(output) != null;
    private static readonly Regex Clipping = new(
        @"(?i)^(?:\[\.\.\.\]|…|\.{3}[ \t]*$|\.{3}\s*\d+\s+(?:tokens|lines) (?:truncated|omitted)\b|(?:\[\s*)?output (?:was )?(?:truncated|clipped)\b)");

    internal string Output => result?.Output ?? "";
    internal bool IsOnlySearch => commands.Count(CommandOperands.IsSearch) == 1;
    internal bool Failed => result?.Status == ToolStatus.Failed;
    internal bool ParserError => result?.Status != ToolStatus.Succeeded &&
        Regex.IsMatch(Output, @"(?im)^\s*(?:\x1b\[[\d;]*m)*ParserError:");
    internal bool DiagnosticOnly => ParserError || powerShellDiagnostic;
    internal bool Complete => result?.Status == ToolStatus.Succeeded && !clipped;

    internal FileAction? Read(ShellCommand operation, string file, bool wholeFile)
    {
        if (BlocksRead(operation, file)) return null;
        var content = DeliversFileContent(operation);
        if (!content && Failed) return null;
        return wholeFile && DeliversWholeFile(operation, content) ? FileAction.ReadFull : FileAction.ReadPart;
    }

    internal FileAction? Write(FileAction kind) => Failed || ParserError ? null : kind;

    internal bool DeliveredBelowLineLimit(ShellCommand operation)
    {
        if (!Complete || commands.Count != 1 || !ShellSyntax.Visible(Output)) return false;
        var limit = ReadLineLimit(operation);
        if (limit == null || !limit.All(char.IsAsciiDigit) || !int.TryParse(limit, out var count)) return false;
        if (operation.Args.Any(arg => arg.StartsWith("-c", StringComparison.Ordinal) || arg.StartsWith("--bytes") ||
            arg.Equals("-Delimiter", StringComparison.OrdinalIgnoreCase))) return false;
        var lines = Output.Count(character => character == '\n') + (Output.EndsWith('\n') ? 0 : 1);
        return lines < count;
    }

    private static string? ReadLineLimit(ShellCommand operation)
    {
        if (operation.Is("head", "tail"))
            return operation.After("-n", "--lines") ?? operation.Args.FirstOrDefault(arg =>
                arg.Length > 1 && arg[0] == '-' && arg.Skip(1).All(char.IsAsciiDigit))?[1..];
        return operation.Is("get-content", "gc", "cat", "type")
            ? operation.After("-Head", "-TotalCount", "-Tail", "-First", "-Last")
            : null;
    }

    private bool BlocksRead(ShellCommand operation, string file) =>
        DiagnosticOnly || Sink(operation) || result?.Status != ToolStatus.Succeeded && ReportedMissing(file);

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
        if (DiagnosticOnly || Sink(operation)) return false;
        var beforeError = Diagnostic.Match(Output) is { Success: true } match && Failed ? Output[..match.Index] : Output;
        return beforeError.Split('\n').Any(line => IsFileContentLine(line.Trim(), operation));
    }

    private bool IsFileContentLine(string value, ShellCommand operation)
    {
        if (!ShellSyntax.Visible(value) || Clipping.IsMatch(value) || value == gitRootLine) return false;
        if (Failed && Missing.IsMatch(value) && value.Contains(':')) return false;
        if (commands.Any(c => c.Is("echo", "write-output", "printf") && c.Args.Contains(value))) return false;
        return !commands.Any(c => CommandOperands.IsSearch(c) && c != operation && Regex.IsMatch(value, @"^(?:[^:]+:)?\d+[:-]"));
    }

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

    internal bool Sink(ShellCommand operation)
    {
        if (RedirectsOutput(operation)) return true;
        for (var index = commands.IndexOf(operation); index >= 0 && index + 1 < commands.Count && commands[index].Separator == "|"; index++)
            if (RedirectsOutput(commands[index + 1]) ||
                commands[index + 1].Is("out-null", "measure-object", "convertfrom-json", "set-content", "add-content", "out-file", "wc"))
                return true;
        return false;
    }

    private static bool RedirectsOutput(ShellCommand operation) => operation.Args.Any(arg => RedirectOutput.IsMatch(arg));

    internal bool OwnsOutput(ShellCommand operation) => commands.Where((c, i) =>
        !(i > 0 && commands[i - 1].Separator == "|" && ShellEffectMessages.IsOutputFilter(c))).All(c =>
        c == operation || Sink(c) || c.Is("true", "false", "wait", "set-content", "add-content", "out-file", "mkdir", "chmod"));
}
