// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;
using Xcmd.Core.SessionFileActions.Shell.Scripts.Python;

namespace Xcmd.Core.SessionFileActions.Shell.Scripts;

// Python and Node scripts that a shell call passes inline, through a here-document, or through a script file that the same call saves.
internal static class EmbeddedScripts
{
    public static List<RecognizedFile> RecognizeCommands(List<ShellCommand> commands, ShellResult result, RecordedPaths paths)
    {
        var files = new List<RecognizedFile>();
        var scripts = new Dictionary<string, string>(paths.Comparer);
        foreach (var operation in commands)
        {
            if (SavedScript(operation, result, paths) is { } saved)
            {
                scripts[saved.Path] = saved.Body;
                continue;
            }
            if (operation.Is("node"))
                files.AddRange(RecognizeJavaScript(operation, result, paths));
            if (RecognizePython(operation, result, paths, scripts) is { } found)
            {
                files.AddRange(found);
                // A script that touches a saved script file makes the saved text out of date.
                foreach (var file in found)
                    scripts.Remove(file.Path);
                continue;
            }
            if (!KeepsSavedScripts(commands, operation))
                scripts.Clear();
        }
        return files;
    }

    // `cat > tool.py <<'EOF'` saves a script that a later command of the same call can run.
    private static (string Path, string Body)? SavedScript(ShellCommand operation, ShellResult result, RecordedPaths paths) =>
        operation.Is("cat") && operation.Body is { } body && operation.Args is [">", var target] &&
        operation.Separator is ";" or "\n" or "&&" &&
        result.ClassifyWrite(FileAction.WriteFull).HasValue && paths.Resolve(target, operation.Directory) is { } saved
            ? (saved, body)
            : null;

    // Returns null when the command runs no Python script. The script source comes from the command
    // or from a script file that an earlier command of the same call saved.
    private static List<RecognizedFile>? RecognizePython(ShellCommand c, ShellResult result, RecordedPaths paths,
        Dictionary<string, string>? scripts = null)
    {
        if (!c.Is("python", "python3", "py"))
            return null;
        var argv = PythonFileActions.ScriptArguments(c);
        var source = c.Body ?? c.FindOptionValue("-c");
        if (source == null && scripts != null && argv.Length > 0 && paths.Resolve(argv[0], c.Directory) is { } script)
            source = scripts.GetValueOrDefault(script);
        return source == null ? null : PythonFileActions.Recognize(source, c, result, paths);
    }

    private static bool KeepsSavedScripts(List<ShellCommand> commands, ShellCommand command) => !ShellPipes.HidesOutput(commands, command) &&
        (command.Is("ls", "dir", "head", "tail", "cat", "rg", "grep", "type", "get-content", "test-path", "true", "wait") ||
         command.Is("echo", "printf") && !command.Args.Any(arg => arg.Contains('>')));

    private static List<RecognizedFile> RecognizeJavaScript(ShellCommand c, ShellResult result, RecordedPaths paths)
    {
        var files = new List<RecognizedFile>();
        var js = c.FindOptionValue("-e", "--eval") ?? c.Body ?? "";
        foreach (Match m in Regex.Matches(js, """\b(readFileSync|writeFileSync|appendFileSync|require|saveAs)\(\s*['"]([^$'"]+)['"]"""))
        {
            var path = m.Groups[2].Value;
            if (!RecordedPaths.LooksLikeFile(path))
                continue;
            var file = paths.ToRecognizedFile(path, m.Groups[1].Value switch
            {
                "writeFileSync" or "saveAs" => result.ClassifyWrite(FileAction.WriteFull),
                "appendFileSync" => result.ClassifyWrite(FileAction.WritePart),
                "readFileSync" when js.Contains("console.log") => result.ClassifyRead(c, path, wholeFile: true),
                _ => null
            }, c.Directory);
            if (file != null)
                files.Add(file);
        }
        return files;
    }

    // `for x in a b; do python tool.py $x > out/$x.txt & done; cat out/*.txt`
    public static List<RecognizedFile> RecognizeLoops(ShellInput input, ShellResult result, RecordedPaths paths)
    {
        var files = new List<RecognizedFile>();
        foreach (var iteration in ShellLoops.Iterations(input.Command, result.Output))
        {
            if (iteration.OutputPath.Length > 0)
                Record(iteration.OutputPath, result.ClassifyWrite(FileAction.WriteFull));
            if (iteration.Read && !result.DiagnosticOnly)
                Record(iteration.OutputPath,
                result.Complete ? FileAction.ReadFull : FileAction.ReadPart);
            var args = iteration.Invocation;
            if (args.Length >= 2)
                RecognizeInvocation(new(args[0], args[1..], paths.WorkingDirectory, null, ""));
        }
        return files;

        void Record(string path, FileAction? action)
        {
            if (paths.ToRecognizedFile(path, action) is { } file)
                files.Add(file);
        }

        void RecognizeInvocation(ShellCommand invocation)
        {
            if (invocation.Is("node"))
                files.AddRange(RecognizeJavaScript(invocation, result, paths));
            files.AddRange(RecognizePython(invocation, result, paths) ?? []);
        }
    }
}
