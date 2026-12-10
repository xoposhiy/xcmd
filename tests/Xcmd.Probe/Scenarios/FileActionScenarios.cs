// @tests agent-session-file-actions
using Xcmd.Core.SessionFileActions;
using Xcmd.Infrastructure;
using Xcmd.Probe.Infrastructure;
using static Xcmd.Probe.Infrastructure.FileActionFixture;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Scenarios;

internal static class FileActionScenarios
{
    internal static readonly Scenario[] All =
    [
        new("session-file-actions-paths", "Resolve paths in the recorded environment", RecordedPathsAndGit),
        new("session-file-actions-powershell-location", "Resolve Get-Location in recorded file writes", PowerShellLocation),
        new("session-file-actions-evidence", "Distinguish returned content, names, edits and entry points", ShellEvidence),
        new("session-file-actions-powershell-diagnostics", "Distinguish failed PowerShell diagnostics from file content", PowerShellDiagnostics),
        new("session-file-actions-log-output", "Keep file actions from the command that produced the output", LogOutput),
        new("session-file-actions-effect-messages", "Recognize file actions from live build and browser output", EffectMessages),
        new("session-file-actions-instances", "Track ownership through deletion, rename and overlapping reads", FileInstances),
        new("session-file-actions-scripts", "Follow observed helper invocations and literal arguments", HelperScripts),
        new("session-file-actions-transcript", "Group completed tool results by message boundaries", MessageBoundaries)
    ];

    private static void PowerShellDiagnostics()
    {
        var blocks = Analyze(
            Shell(1, InvalidReadList, "\u001b[31;1m" + ParserError + "\u001b[0m", false),
            Shell(2, InvalidReadOperand, BindingError, false),
            Shell(3, PartialRead, PartialReadOutput, false),
            Shell(4, "Get-Content saved-error.txt", ParserError));
        Check(blocks[0].Files.Count == 0 && blocks[1].Files.Count == 0, "Neither failure returns file content");
        Equal(FileAction.Read | FileAction.Locate, blocks[2].Files["docs/{draft}.md"], "A real read before a later failure still counts");
        Equal(FileAction.Read | FileAction.Locate, blocks[3].Files["saved-error.txt"], "A successful read may return a saved diagnostic");
    }

    private static void RecordedPathsAndGit()
    {
        var paths = new RecordedPaths(Root, "D:/Users/Example");
        Equal("D:/Users/Example/notes.txt", paths.File("~/notes.txt", Root), "Recorded home");
        Equal("skill/a b.js", paths.File("file:///C:/repo/skill/a%20b.js", Root), "File URI");
        Equal("skill/a.js", paths.File("/c/repo/skill/./a.js", Root), "MSYS drive");
        Equal("//server/share/x", paths.File(@"\\server\share\..\x", Root), "UNC share boundary");
        Equal("/tmp/a", paths.File("/tmp/a", Root), "Unmapped shell temp directory");
        var unix = new RecordedPaths("/work");
        Check(!unix.Comparer.Equals("A", "a"), "Unix file names keep their case");
        Equal("~/x", unix.File("~/x", "/work"), "Unknown home stays symbolic");
        var git = Analyze(Shell(1, "cd /c/repo/skill && git diff a.js", "--- a/skill/a.js\n+++ b/skill/a.js"));
        Equal("skill/a.js", git[0].Files.Keys.Single(), "Diff header relative to repository");
        var relative = Analyze(Shell(1, "git -C skill diff --relative a.js", "--- a/a.js\n+++ b/a.js"));
        Equal("skill/a.js", relative[0].Files.Keys.Single(), "Explicit relative diff");
        var listed = Analyze(Shell(1, "git -C skill ls-files", "a.js"));
        Equal("skill/a.js", listed[0].Files.Keys.Single(), "Listing in the Git working directory");
        var nested = Analyze(Shell(1, "git -C child rev-parse --show-toplevel", "C:/repo/child"),
            Shell(2, "cd child/sub && git diff", "--- a/sub/file.js"));
        Equal("child/sub/file.js", nested[1].Files.Keys.Single(), "A recorded nested repository supplies the diff root");
    }

    private static void ShellEvidence()
    {
        var blocks = Analyze(Shell(1, "rg --files", "spec.md"), Shell(2, "rg -n term", "spec.md:8:term"),
            Shell(3, "python tools/run.py example.txt", "ok"), Shell(4, "cat missing.txt", "cat: missing.txt: No such file", false),
            Shell(5, "echo 'cat hidden.py'"), Shell(6, "cat > log.txt <<'END'\nrm real.py\nEND"));
        Equal(FileAction.Locate, blocks[0].Files["spec.md"], "Listed file");
        Equal(FileAction.Read | FileAction.Locate, blocks[1].Files["spec.md"], "Search excerpt");
        Equal(FileAction.Execute | FileAction.Locate, blocks[2].Files["tools/run.py"], "Executed script");
        Equal(FileAction.Locate, blocks[2].Files["example.txt"], "Argument to script");
        Check(blocks[3].Files.Count == 0 && blocks[4].Files.Count == 0, "Failed read and quoted data");
        Equal("log.txt", blocks[5].Files.Keys.Single(), "Here-document body is data");
        var search = Analyze(Shell(1, "grep -n first a.md; grep -n broken b.md", "2:first\ngrep: Invalid regular expression"))[0];
        Check(search.Files["a.md"].HasFlag(FileAction.Read) && !search.Files["b.md"].HasFlag(FileAction.Read), "Attribute bare numbers to the matching search");
    }

    private static void PowerShellLocation()
    {
        var call = Shell(1, """
            $value = @'
            Example content
            '@
            [IO.File]::WriteAllText((Join-Path (Get-Location) 'src/Main.cs'), $value)
            $dir = (get-location).Path
            [IO.File]::WriteAllText((Join-Path $dir 'notes.md'), $value)
            [IO.File]::WriteAllText((Join-Path 'Get-Location' 'literal.txt'), $value)
            """) with { Directory = Root + "/project" };

        var paths = Analyze(call).Single().Files.Keys;
        Equal("project/Get-Location/literal.txt,project/notes.md,project/src/Main.cs", string.Join(',', paths.Order(StringComparer.Ordinal)),
            "Resolve the command from the recorded working directory and preserve the quoted folder name");
    }

    private static void LogOutput()
    {
        const string log = """
              Determining projects to restore...
              Example -> C:\repo\bin\Example.dll
            Published dist/app.exe
            - Downloaded file example to "temp/example.zip"
            Full output saved to: temp/prior.log
            Started tools/check.ps1
            """;

        var blocks = Analyze(
            Shell(1, "Get-Content build.log,build.err.log -Tail 18; git diff --check; rg -n '^FAIL' check.log", log),
            Shell(2, "tail -n 10 build.log", log),
            Shell(3, "cat build.log | head -10", log),
            Shell(4, "rg -n Example build.log", @"build.log:4:  Example -> C:\repo\bin\Example.dll"),
            Shell(5, "python -c \"print(open('build.log').read())\"", log),
            Shell(6, "Get-Content build.log > copy.log; Set-Content note.txt 'checked'", log),
            Shell(7, "dotnet build; Get-Content build.log", log),
            Shell(8, "dotnet build | tail -n 10 build.log", log),
            Shell(9, "git show HEAD:build.log", log));

        foreach (var block in blocks)
        {
            Check(!block.Files.Keys.Any(path => path is "bin/Example.dll" or "dist/app.exe" or "temp/example.zip" or
                "temp/prior.log" or "tools/check.ps1"), $"Call {block.Boundary} did not cause actions from the log");
        }
        foreach (var block in blocks.Take(4))
            Equal(FileAction.Read | FileAction.Locate, block.Files["build.log"], "The returned log content counts as a read");
        Equal(FileAction.Edit | FileAction.Locate, blocks[5].Files["copy.log"], "Redirecting output writes the target file");
        Equal(FileAction.Edit | FileAction.Locate, blocks[5].Files["note.txt"], "An explicit write keeps its file action");
    }

    private static void EffectMessages()
    {
        const string assembly = @"  Example -> C:\repo\bin\Example.dll";
        const string scriptOutput = $"  Determining projects to restore...\n{assembly}\nPublished dist/app.exe\nStarted dist/app.exe";
        const string download = """- Downloaded file example to "temp/example.zip" """;
        var blocks = Analyze(
            Shell(1, "$env:BUILD_MODE = 'release'; dotnet build | tail -n 10", assembly),
            Shell(2, "pwsh -File tools/prepare.ps1; Get-Process Example | Select-Object Name,Path", scriptOutput),
            Shell(3, "playwright-cli resize 1024 768; playwright-cli run-code example", download));

        Equal(FileAction.Edit | FileAction.Locate, blocks[0].Files["bin/Example.dll"], "The build reports its own output file");
        Equal(FileAction.Edit | FileAction.Locate, blocks[1].Files["bin/Example.dll"], "The script reports build output");
        Equal(FileAction.Edit | FileAction.Execute | FileAction.Locate, blocks[1].Files["dist/app.exe"],
            "The script publishes and starts the executable");
        Equal(FileAction.Edit | FileAction.Locate, blocks[2].Files["temp/example.zip"], "The browser reports a downloaded file");
    }

    private static void FileInstances()
    {
        var blocks = Analyze(Change(1, "add", "draft.md"), Change(2, "update", "draft.md", "spec.md"), Shell(3, "cat spec.md", "text"),
            Change(4, "delete", "spec.md"), Change(5, "add", "spec.md"), Shell(6, "cat spec.md", ""));
        Check(blocks.Take(4).All(b => b.CreatedThenRead.Count > 0) && blocks.Skip(4).All(b => b.CreatedThenRead.Count == 0), "Track both file instances");
        var overlap = Analyze(Change(1, "add", "a.md") with { End = 5 }, Shell(2, "cat a.md", "content"));
        Check(overlap.All(b => b.CreatedThenRead.Count == 0), "Concurrent calls have no proven read order");
        var compound = Analyze(Shell(1, "mkdir run && echo new > run/log.txt; cat run/log.txt", "new"));
        Equal("run/log.txt", compound[0].CreatedThenRead.Single(), "Creation and read inside one invocation");
    }

    private static void HelperScripts()
    {
        var blocks = Analyze(Shell(1, "cat > gen.py <<'PY'\nimport sys\nopen(f'{sys.argv[1]}.json','w')\nPY"),
            Shell(2, "python gen.py one"), Change(3, "delete", "gen.py"), Shell(4, "python gen.py two"),
            Shell(5, "for n in 2 4; do echo $n > log_$n.txt & done; wait; cat log_?.txt", "2\n4"),
            Shell(6, "$dir = Join-Path ([IO.Path]::GetTempPath()) 'run'\nfunction Save([string]$name) {\n$target = Join-Path $dir \"$name file.txt\"\n[IO.File]::WriteAllText($target, 'value')\n}\nSave 'first'\nif ($unknown) {\nSave 'maybe'\n}"));
        Check(!blocks[0].Files.ContainsKey("one.json") && blocks[1].Files["one.json"].HasFlag(FileAction.Edit), "Require a script invocation");
        Check(!blocks[3].Files.ContainsKey("two.json"), "A deleted script has no known body");
        Check(blocks[4].Files["log_4.txt"].HasFlag(FileAction.Read), "Bounded loop and visible content");
        Equal("%TEMP%/run/first file.txt", blocks[5].Files.Keys.Single(), "Bind called PowerShell functions");
    }

    private static void MessageBoundaries()
    {
        var paired = FileActionTranscript.Read([
            """{"type":"user","cwd":"/repo","message":{"content":"inspect"}}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","id":"r","name":"Read","input":{"file_path":"a.md"}}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Checking progress"}]}}""",
            """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"r","content":"spec"}]}}"""]);
        var read = paired.Calls.Single();
        Equal((1, 2, 4), (read.Block, read.Line, read.End), "A Claude result keeps the boundary of its request");
        var legacy = FileActionTranscript.Read([
            """{"type":"session_meta","payload":{"cwd":"/repo"}}""",
            """{"type":"response_item","payload":{"type":"message","role":"assistant"}}""",
            """{"type":"response_item","payload":{"type":"function_call","call_id":"c","name":"exec_command","arguments":"{\"cmd\":\"cat spec.md\"}"}}""",
            """{"type":"response_item","payload":{"type":"function_call_output","call_id":"c","output":"{\"output\":\"rules\",\"exit_code\":0}"}}"""]);
        Check(new FileActionSession(legacy.Root).Analyze(legacy.Calls).Single().Files["spec.md"].HasFlag(FileAction.Read), "Legacy Codex call and result");
        var trace = FileActionTranscript.Read([
            """{"type":"session_meta","payload":{"id":"a","cwd":"C:/repo"}}""",
            """{"payload":{"type":"item_completed","item":{"type":"UserMessage"}}}""",
            """{"payload":{"type":"item_completed","item":{"type":"ImageView","path":"a.png"}}}""",
            """{"payload":{"type":"item_completed","item":{"type":"AgentMessage"}}}""",
            """{"payload":{"thread_id":"other","type":"item_completed","item":{"type":"ImageView","path":"other.png"}}}""",
            """{"payload":{"type":"item_completed","item":{"type":"FileChange","changes":{"a.png":{"type":"delete"}}}}}"""]);
        var blocks = new FileActionSession(trace.Root).Analyze(trace.Calls);
        Equal("2,4", string.Join(',', blocks.Select(b => b.Boundary)), "Physical line numbers of messages");
        Equal(FileAction.Edit | FileAction.Locate, blocks[1].Files["a.png"], "Delete counts as edit");
    }
}
