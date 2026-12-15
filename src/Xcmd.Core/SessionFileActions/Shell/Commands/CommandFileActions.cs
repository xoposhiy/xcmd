// @implements agent-session-file-actions

using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Commands;

// The files that one parsed command reads, writes or names in its arguments and redirections.
internal sealed class CommandFileActions(List<ShellCommand> commands, ShellCommand command, ShellResult result, RecordedPaths paths)
{
    private readonly List<RecognizedFile> files = [];

    public List<RecognizedFile> Recognize(PowerShellVariables variables)
    {
        var c = command;
        var operands = CommandArguments.FileOperands(c, variables).ToArray();
        RecognizeOperands(c, operands, variables);
        if (BrowserFileRead.FindTarget(c, commands, result) is { } browserFile)
            Record(browserFile, FileAction.ReadPart);
        RecognizeRedirections(c, variables);
        return files;
    }

    private void RecognizeOperands(ShellCommand c, string[] operands, PowerShellVariables variables)
    {
        if (ReadCommands.IsRead(c))
        {
            foreach (var (path, action) in ReadCommands.Actions(c, operands, commands, result))
                Record(path, action);
        }
        else if (SearchCommand.IsSearch(c))
            files.AddRange(new SearchCommand(commands, c, result, paths).Recognize());
        else if (c.Is("set-content", "add-content", "out-file", "tee", "new-item"))
            RecognizeWrite(c, operands, variables);
        else if (c.Is("cp", "copy", "copy-item", "mv", "move", "move-item", "rename-item", "rm", "del", "remove-item", "touch",
            "get-item", "test-path", "get-filehash", "wc", "source", "."))
        {
            foreach (var path in operands)
                Record(path);
        }
        else if (c.Is("python", "python3", "py", "node", "bash", "sh", "pwsh", "powershell", "dotnet", "ruby", "perl"))
            RecognizeScriptOperands(c, operands);
        else if (!c.Is("git", "echo", "write-output", "printf") && !c.Name.StartsWith('$') && !c.Name.StartsWith('['))
        {
            if (CommandArguments.IsExplicitPath(c.Name))
                Record(c.Name);
            foreach (var path in operands.Where(CommandArguments.IsExplicitPath))
                Record(path);
        }
    }

    private void RecognizeScriptOperands(ShellCommand c, string[] operands)
    {
        if (c.Args.Intersect(["-c", "-Command", "-m", "-", "-e", "--eval"], StringComparer.OrdinalIgnoreCase).Any())
            return;
        foreach (var path in operands.Where(p => RecordedPaths.LooksLikeFile(p) || CommandArguments.IsExplicitPath(p)))
            Record(path);
    }

    private void RecognizeWrite(ShellCommand c, string[] operands, PowerShellVariables variables)
    {
        if (c.Is("new-item") && c.Args.Contains("Directory", StringComparer.OrdinalIgnoreCase))
            return;
        // A named path with an unknown value, such as `-LiteralPath $script`, still names the target, so other operands are not the target.
        var named = c.FindOptionValue("-Path", "-LiteralPath", "-FilePath");
        // A named `(Join-Path ...)` spans several words, which only the grouped operands keep together.
        var target = named == null || named.StartsWith('(') ? operands.FirstOrDefault() : variables.Expand(named, c.Directory);
        if (target == null)
            return;
        var append = c.Is("add-content") || c.Args.Intersect(["-a", "--append", "-Append"], StringComparer.OrdinalIgnoreCase).Any();
        var pipelineEdit = PreviousReadsTarget(c, target);
        Record(target, result.ClassifyWrite(append || pipelineEdit ? FileAction.WritePart : FileAction.WriteFull));
    }

    private bool PreviousReadsTarget(ShellCommand c, string target)
    {
        var index = commands.IndexOf(c);
        var targetPath = paths.Resolve(target, c.Directory);
        for (var i = index - 1; i >= 0 && commands[i].Separator == "|"; i--)
        {
            var upstream = commands[i];
            var sources = upstream.Is("(get-content") ? upstream.Args.TakeWhile(arg => !arg.StartsWith("-replace")).Select(path => path.TrimEnd(')')) :
                ReadCommands.IsRead(upstream) ? ReadCommands.ReadTargets(upstream) : [];
            if (targetPath != null && sources
                .Any(path => paths.Comparer.Equals(targetPath, paths.Resolve(path, upstream.Directory))))
                return true;
        }
        return false;
    }

    private void RecognizeRedirections(ShellCommand c, PowerShellVariables variables)
    {
        if (c.Is("curl", "wget"))
            Record(c.FindOptionValue("-o", "--output", "--output-document"), result.ClassifyWrite(FileAction.WriteFull));
        foreach (var arg in c.Args.Where(a => a.StartsWith("--filename=")))
            Record(arg[11..], result.ClassifyWrite(FileAction.WriteFull));
        for (var i = 1; i < c.Args.Length; i++)
        {
            if (!CommandArguments.IsRedirect(c.Args[i - 1]) || variables.Expand(c.Args[i], c.Directory) is not { } target ||
                target.ToLowerInvariant() is "/dev/null" or "$null" or "nul")
                continue;
            Record(target, result.ClassifyWrite(c.Args[i - 1].EndsWith(">>") ? FileAction.WritePart : FileAction.WriteFull));
        }
    }

    private void Record(string? path, FileAction? action = null)
    {
        if (paths.ToRecognizedFile(path, action, command.Directory) is { } file)
            files.Add(file);
    }
}
