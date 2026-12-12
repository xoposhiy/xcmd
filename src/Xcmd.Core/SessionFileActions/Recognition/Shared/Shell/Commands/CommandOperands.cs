// @implements agent-session-file-actions
namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal sealed class CommandOperands(List<ShellCommand> commands, ShellCommand command, ShellResult result, FileActionEvidence evidence)
{
    internal void Observe(PowerShellVariables variables)
    {
        var c = command;
        var operands = CommandArguments.Operands(c, variables).ToArray();
        if (ReadCommands.IsRead(c)) ReadCommands.Observe(c, operands, commands, result, evidence);
        else if (SearchCommand.IsSearch(c)) new SearchCommand(commands, c, result, evidence).Observe();
        else if (c.Is("set-content", "add-content", "out-file", "tee", "new-item")) Write(c, operands);
        else if (c.Is("cp", "copy", "copy-item", "mv", "move", "move-item", "rename-item", "rm", "del", "remove-item", "touch",
            "get-item", "test-path", "get-filehash", "wc", "source", "."))
        {
            foreach (var path in operands) Record(path);
        }
        else if (c.Is("python", "python3", "py", "node", "bash", "sh", "pwsh", "powershell", "dotnet", "ruby", "perl"))
        {
            if (!c.Args.Intersect(["-c", "-Command", "-m", "-", "-e", "--eval"], StringComparer.OrdinalIgnoreCase).Any())
                foreach (var path in operands.Where(p => RecordedPaths.LooksLikeFile(p) || CommandArguments.IsExplicitPath(p))) Record(path);
        }
        else if (!c.Is("git", "echo", "write-output", "printf") && !c.Name.StartsWith('$') && !c.Name.StartsWith('['))
        {
            if (CommandArguments.IsExplicitPath(c.Name)) Record(c.Name);
            foreach (var path in operands.Where(CommandArguments.IsExplicitPath)) Record(path);
        }
        Redirections(c, variables);
    }

    private void Write(ShellCommand c, string[] operands)
    {
        if (c.Is("new-item") && c.Args.Contains("Directory", StringComparer.OrdinalIgnoreCase)) return;
        var target = operands.FirstOrDefault();
        if (c.After("-Path", "-LiteralPath", "-FilePath") is { } named)
            target = operands.FirstOrDefault(path => path == named) ?? target;
        if (target == null) return;
        var append = c.Is("add-content") || c.Args.Intersect(["-a", "--append", "-Append"], StringComparer.OrdinalIgnoreCase).Any();
        var pipelineEdit = PreviousReadsTarget(c, target);
        Record(target, result.Write(append || pipelineEdit ? FileAction.WritePart : FileAction.WriteFull));
    }

    private bool PreviousReadsTarget(ShellCommand c, string target)
    {
        var index = commands.IndexOf(c);
        var targetPath = evidence.Paths.Absolute(target, c.Directory);
        for (var i = index - 1; i >= 0 && commands[i].Separator == "|"; i--)
        {
            var upstream = commands[i];
            var sources = upstream.Is("(get-content") ? upstream.Args.TakeWhile(arg => !arg.StartsWith("-replace")).Select(path => path.TrimEnd(')')) :
                ReadCommands.IsRead(upstream) ? ReadCommands.Targets(upstream) : [];
            if (targetPath != null && sources
                .Any(path => evidence.Paths.Comparer.Equals(targetPath, evidence.Paths.Absolute(path, upstream.Directory)))) return true;
        }
        return false;
    }

    private void Redirections(ShellCommand c, PowerShellVariables variables)
    {
        if (c.Is("curl", "wget")) Record(c.After("-o", "--output", "--output-document"), result.Write(FileAction.WriteFull));
        foreach (var arg in c.Args.Where(a => a.StartsWith("--filename="))) Record(arg[11..], result.Write(FileAction.WriteFull));
        for (var i = 1; i < c.Args.Length; i++)
        {
            if (!CommandArguments.IsRedirect(c.Args[i - 1]) || variables.Expand(c.Args[i], c.Directory) is not { } target ||
                target.ToLowerInvariant() is "/dev/null" or "$null" or "nul") continue;
            Record(target, result.Write(c.Args[i - 1].EndsWith(">>") ? FileAction.WritePart : FileAction.WriteFull));
        }
    }

    private void Record(string? path, FileAction? action = null) => evidence.Record(path, action, command.Directory);
}
