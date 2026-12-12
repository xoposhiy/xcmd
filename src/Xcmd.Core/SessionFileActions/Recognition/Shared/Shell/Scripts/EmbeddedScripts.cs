// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Recognition.Shared;

internal static class EmbeddedScripts
{
    internal static void ObserveCommands(List<ShellCommand> commands, ShellResult result, FileActionEvidence evidence)
    {
        var scripts = new Dictionary<string, string>(evidence.Paths.Comparer);
        foreach (var operation in commands)
        {
            if (operation.Is("cat") && operation.Body is { } body && operation.Args is [">", var target] &&
                operation.Separator is ";" or "\n" or "&&" &&
                result.Write(FileAction.WriteFull).HasValue && Key(operation, target, evidence) is { } saved)
            {
                scripts[saved] = body;
                continue;
            }
            if (Observe(operation, result, evidence, scripts)) continue;
            if (!ReadOnly(commands, operation)) scripts.Clear();
        }
    }

    private static bool Observe(ShellCommand c, ShellResult result, FileActionEvidence evidence,
        Dictionary<string, string>? scripts = null)
    {
        void Record(string path, FileAction? action)
        {
            evidence.Record(path, action, c.Directory);
            if (scripts != null && Key(c, path, evidence) is { } mentioned) scripts.Remove(mentioned);
        }
        if (c.Is("node")) JavaScript(c, result, Record);
        if (!c.Is("python", "python3", "py")) return false;
        var argv = c.Args.SkipWhile(arg => arg is "-u" or "-B" or "-I" or "--").ToArray();
        var source = c.Body ?? c.After("-c");
        if (source == null && scripts != null && argv.Length > 0 && Key(c, argv[0], evidence) is { } script)
            source = scripts.GetValueOrDefault(script);
        if (source == null) return false;
        new PythonFileExpressions(argv, Record, result, c, path => Key(c, path, evidence))
            .Analyze(source);
        return true;
    }

    private static string? Key(ShellCommand command, string path, FileActionEvidence evidence) =>
        evidence.Paths.Absolute(path, command.Directory);

    private static bool ReadOnly(List<ShellCommand> commands, ShellCommand command) => !ShellPipes.Sink(commands, command) &&
        (command.Is("ls", "dir", "head", "tail", "cat", "rg", "grep", "type", "get-content", "test-path", "true", "wait") ||
         command.Is("echo", "printf") && !command.Args.Any(arg => arg.Contains('>')));

    private static void JavaScript(ShellCommand c, ShellResult result, Action<string, FileAction?> record)
    {
        var js = c.After("-e", "--eval") ?? c.Body ?? "";
        foreach (Match m in Regex.Matches(js, """\b(readFileSync|writeFileSync|appendFileSync|require|saveAs)\(\s*['"]([^$'"]+)['"]"""))
        {
            var path = m.Groups[2].Value;
            if (RecordedPaths.LooksLikeFile(path)) record(path, m.Groups[1].Value switch
            {
                "writeFileSync" or "saveAs" => result.Write(FileAction.WriteFull),
                "appendFileSync" => result.Write(FileAction.WritePart),
                "readFileSync" when js.Contains("console.log") => result.Read(c, path, wholeFile: true),
                _ => null
            });
        }
    }

    internal static void ObserveLoops(ShellInput input, ShellResult result, FileActionEvidence evidence)
    {
        foreach (var iteration in ShellLoops.Iterations(input.Command, result.Output))
        {
            if (iteration.OutputPath.Length > 0) evidence.Record(iteration.OutputPath, result.Write(FileAction.WriteFull));
            if (iteration.Read && !result.DiagnosticOnly) evidence.Record(iteration.OutputPath,
                result.Complete ? FileAction.ReadFull : FileAction.ReadPart);
            var args = iteration.Invocation;
            if (args.Length >= 2) Observe(new(args[0], args[1..], evidence.Directory ?? "", null, ""), result, evidence);
        }
    }
}
