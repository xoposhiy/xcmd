// @tests agent-session-file-actions
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Infrastructure.SessionInspection.ToolCalls;
using Xcmd.Probe.Infrastructure;
using static Xcmd.Probe.Infrastructure.FileActionFixture;
using static Xcmd.Probe.Infrastructure.ProbeContext;

namespace Xcmd.Probe.Scenarios;

internal static class FileActionScenarios
{
    internal static readonly Scenario[] All =
    [
        new("session-file-actions-paths", "Resolve file paths from one call", Paths),
        new("session-file-actions-reads", "Distinguish complete, partial and undelivered reads", Reads),
        new("session-file-actions-writes", "Distinguish full writes, partial writes and path mentions", Writes),
        new("session-file-actions-output", "Attribute tool output to the operation that produced it", Output),
        new("session-file-actions-scripts", "Recognize inline scripts without previous calls", Scripts),
        new("session-file-actions-transcript", "Normalize Codex and Claude calls and join Codex polls", Transcripts)
    ];

    private static void Paths()
    {
        Expect(Shell("cat ./setup.md", "[Help](help.md) and See config.json", directory: Root + "/docs"),
            ("docs/setup.md", FileAction.ReadFull), ("docs/help.md", null));
        Expect(Shell("cat setup.md", "[Help](C:/repo/docs/help.md#options) and [Setup](./install.md#start)"),
            ("setup.md", FileAction.ReadFull), ("docs/help.md", null), ("install.md", null));
        Expect(Shell("cat ~/notes.txt", "notes"));
        Expect(Shell("cat ~/notes.txt; echo /home/test/notes.txt", "notes\n/home/test/notes.txt"),
            ("/home/test/notes.txt", FileAction.ReadFull));
        Expect(Shell("cat a.md", "notes", directory: null));
        Expect(Shell("cat C:/other/notes.txt", "notes", directory: null), ("C:/other/notes.txt", FileAction.ReadFull));
        Expect(Shell("rg --files", "spec.md\nreadme"), ("spec.md", null), ("readme", null));
        Expect(Shell("cd sub && rg --files", "a.md"), ("sub/a.md", null));
        const string SearchAfterScript = """
            cd sub && python - <<'EOF'
            print('done')
            EOF
            grep -n "Value" Output/a.txt; cd .. && grep -rn "Value" docs
            """;
        Expect(Shell(SearchAfterScript, "done\n3:Value\ndocs/help.md:3:Value"), ("sub/Output/a.txt", FileAction.ReadPart), ("docs/help.md", FileAction.ReadPart));
        Expect(Shell("grep -rnoE 'Value' . | sed -E 's/:[0-9]+:/: /' | sort | uniq -c",
            "      2 ./docs/help.md: Value\n      1 ./notes.md: Value"),
            ("docs/help.md", FileAction.ReadPart), ("notes.md", FileAction.ReadPart));
        Expect(Shell("cat docs/guide.md", "Run ./scripts/build.ps1 first."),
            ("docs/guide.md", FileAction.ReadFull), ("scripts/build.ps1", null));
        Expect(Shell("git diff --stat", " .../Shared/Output}/ShellOutput.cs |  4 ++--\n 1 file changed"));
        Expect(Shell("cat Tool.csproj", "<Reference HintPath=\"$(ToolsPath)/Roslyn/Compiler.dll\" />"), ("Tool.csproj", FileAction.ReadFull));
        Expect(Shell("cmd /d /c check.cmd; robocopy src out /E /NFL"));
        Expect(Shell("cat app.js", "//console.log(value)"), ("app.js", FileAction.ReadFull));
        Expect(Shell("git diff", "--- a/docs/help.md\n+++ b/docs/help.md\n@@ -1 +1 @@"));
        Expect(Shell("git diff -- docs/help.md", "--- a/docs/help.md\n+++ b/docs/help.md\n@@ -1 +1 @@"),
            ("docs/help.md", FileAction.ReadPart));
        Expect(Shell("git diff ../help.md; git diff chapter.md",
            "--- a/docs/help.md\n+++ b/docs/help.md\n@@ -1 +1 @@\n--- a/docs/intro/chapter.md\n+++ b/docs/intro/chapter.md\n@@ -1 +1 @@",
            directory: Root + "/docs/intro"), ("docs/help.md", FileAction.ReadPart), ("docs/intro/chapter.md", FileAction.ReadPart));
        Expect(Shell("git diff -- help.md", "--- a/other/help.md\n+++ b/other/help.md\n@@ -1 +1 @@", directory: Root + "/docs"));
        Expect(Shell("git diff docs/ | head -150", "--- a/project/docs/help.md\n+++ b/project/docs/help.md\n@@ -1 +1 @@",
            directory: Root + "/project"), ("project/docs/help.md", FileAction.ReadPart));
        Expect(Shell("git diff docs/", "--- a/other/docs/help.md\n+++ b/other/docs/help.md\n@@ -1 +1 @@",
            directory: Root + "/project"));
        Expect(Shell("git log -p -2 -- help.md", "--- a/docs/help.md\n+++ b/docs/help.md\n@@ -1 +1 @@", directory: Root + "/docs"),
            ("docs/help.md", FileAction.ReadPart));
        Expect(Shell("git ls-files", "warning: unable to access 'C:/User Config/git/ignore': Permission denied"),
            ("C:/User Config/git/ignore", null));
        Expect(Shell("git diff --relative", "--- a/help.md\n+++ b/help.md\n@@ -1 +1 @@", directory: Root + "/docs"),
            ("docs/help.md", FileAction.ReadPart));
        Expect(Shell("git rev-parse --show-toplevel && git show HEAD~1:docs/help.md", "C:/repo\nFull help", directory: Root + "/docs"),
            ("docs/help.md", FileAction.ReadFull));
        Expect(Shell("git rev-parse --show-toplevel && git show HEAD:docs/help.md", "C:/repo\nC:/repo/config.json\n[Setup](setup.md)"),
            ("docs/help.md", FileAction.ReadFull), ("config.json", null), ("docs/setup.md", null));
        Expect(Shell("cat docs/setup.md notes/setup.md", "[Help](help.md)"),
            ("docs/setup.md", FileAction.ReadFull), ("notes/setup.md", FileAction.ReadFull));
        Expect(Shell("git -C docs ls-files", "a.md"), ("docs/a.md", null));
        Expect(Shell("git diff", "--- a/docs/help.md"));
    }

    private static void Reads()
    {
        Expect(Shell("cat a.md", "text"), ("a.md", FileAction.ReadFull));
        Expect(Shell("cat a.md b.md", "clipped text", truncated: true), ("a.md", FileAction.ReadPart), ("b.md", FileAction.ReadPart));
        Expect(Shell("cat a.md b.md", "text\n...\nmore"), ("a.md", FileAction.ReadPart), ("b.md", FileAction.ReadPart));
        Expect(Shell("cat a.md", "```\n...\n```"), ("a.md", FileAction.ReadFull));
        Expect(Shell("cat a.md b.md", status: null), ("a.md", FileAction.ReadPart), ("b.md", FileAction.ReadPart));
        Expect(Shell("cat a.md", "text", status: null), ("a.md", FileAction.ReadPart));
        Expect(Shell("head a.md", "text"), ("a.md", FileAction.ReadPart));
        Expect(Shell("Get-Content a.md -Head 2", "first\nsecond\n"), ("a.md", FileAction.ReadPart));
        Expect(Shell("Get-Content a.md -Tail 5", "first\r\nsecond\r\n"), ("a.md", FileAction.ReadFull));
        Expect(Shell("head -n 5 a.md", "first\nsecond", truncated: true), ("a.md", FileAction.ReadPart));
        Expect(Shell("tail -n 5 a.md; echo done", "text\ndone"), ("a.md", FileAction.ReadPart));
        Expect(Shell("Get-Content a.md -ErrorAction SilentlyContinue", "text"), ("a.md", FileAction.ReadFull));
        Expect(Shell("$release = (Get-Content a.md -Raw).Trim(); $release", "text"), ("a.md", FileAction.ReadFull));
        Expect(Shell("$release = Get-Content a.md -Raw; $release.Trim()", "text"), ("a.md", FileAction.ReadFull));
        Expect(Shell("$release = Get-Content a.md -Raw; $release.trim()", "text", truncated: true),
            ("a.md", FileAction.ReadPart));
        Expect(Shell("$release = Get-Content a.md -Raw; $release.Trim() | Out-Null; Write-Output 'done'", "done"), ("a.md", null));
        Expect(Shell("$release = Get-Content a.md; $release = 'different'; $release", "different"), ("a.md", null));
        Expect(Shell("$goRoot = go env GOROOT; $code = Get-Content -LiteralPath (Join-Path $goRoot 'src/shell.go'); $code[1..3]", "source"));
        Expect(Shell("$source = 'lib'; $text = Get-Content -LiteralPath (Join-Path $source 'build script.ps1'); $text", "source"),
            ("lib/build script.ps1", FileAction.ReadFull));
        Expect(Shell("$root = Join-Path (Get-Location) 'Local Files'; Get-Content -LiteralPath (Join-Path $root 'latest.txt')", "release"),
            ("Local Files/latest.txt", FileAction.ReadFull));
        Expect(Shell("$root = Get-Item -LiteralPath 'Local Files'; Get-Content -LiteralPath (Join-Path $root 'latest.txt')", "release"),
            ("Local Files/latest.txt", FileAction.ReadFull));
        Expect(Shell("$root = Get-Item -LiteralPath 'Local Files' | Select-Object Name; Get-Content -LiteralPath (Join-Path $root 'latest.txt')", "other output"));
        Expect(Shell("$json = Get-Content settings.json -Raw | ConvertFrom-Json; $json.window.size", "800"),
            ("settings.json", FileAction.ReadPart));
        Expect(Shell("$json = Get-Content settings.json -Raw | ConvertFrom-Json; $json.window | Out-Null; Write-Output 'done'", "done"),
            ("settings.json", null));
        Expect(Shell("rg -n TODO a.md", "2:TODO"), ("a.md", FileAction.ReadPart));
        Expect(Shell("rg -l TODO", "a.md"), ("a.md", null));
        Expect(Shell("rg TODO", "a.md:TODO"), ("a.md", FileAction.ReadPart));
        Expect(Shell("rg -n 'left|right' a.md; rg -n 'up|down' b.md", "3:right\n8:down"),
            ("a.md", FileAction.ReadPart), ("b.md", FileAction.ReadPart));
        Expect(Shell("Select-String -Path errors.log -Pattern 'FAIL|ERROR' | ForEach-Object Line", "ERROR in build"),
            ("errors.log", FileAction.ReadPart));
        Expect(Shell("rg -n old a.md | Out-Null; Write-Output 'a.md:1:old'", "a.md:1:old"), ("a.md", null));
        Expect(Shell("rg -n Compiler src/Some.Compiler", "src/Some.Compiler/Hit.cs:2: Compiler warning"),
            ("src/Some.Compiler", null), ("src/Some.Compiler/Hit.cs", FileAction.ReadPart));
        Expect(Shell("grep -o search a.md | sort > refs.txt; cat saved.log", "search result"),
            ("a.md", null), ("refs.txt", FileAction.WriteFull), ("saved.log", FileAction.ReadFull));
        Expect(Shell("""grep -n "<h2\|href=\"#\"" docs/a.md""", "2:<h2>Heading</h2>"), ("docs/a.md", FileAction.ReadPart));
        Expect(Shell("""grep -n -o "sample.\{0,30\}" a.md | sed -n '2,$p' | cut -c1-12""", "8:sample"), ("a.md", FileAction.ReadPart));
        Expect(Shell("Get-Content a.md | Out-Null; Write-Output 'done'", "done"), ("a.md", null));
        Expect(Shell("cat missing.txt", "cat: missing.txt: No such file", ToolStatus.Failed), ("missing.txt", null));
        Expect(Shell("cat unread.txt", "", ToolStatus.Failed), ("unread.txt", null));
        Expect(Shell("Get-Content a.md", ParserError, ToolStatus.Failed), ("a.md", null));
        Expect(Shell(InvalidReadOperand, BindingError, ToolStatus.Failed), ("src/Inspector{Header}.cs", null));
        Expect(Shell(PartialRead, PartialReadOutput, ToolStatus.Failed), ("docs/{draft}.md", FileAction.ReadFull));
        Expect(Shell("Get-Content saved-error.txt", ParserError), ("saved-error.txt", FileAction.ReadFull));
        Expect(Shell("cat a.md; rg TODO a.md", "text\nTODO"), ("a.md", FileAction.ReadFull), ("a.md", FileAction.ReadPart));
        Expect(Shell("grep -n first a.md; grep -n broken b.md", "2:first\ngrep: Invalid regular expression", ToolStatus.Failed),
            ("a.md", FileAction.ReadPart), ("b.md", null));
        Expect(Shell("""grep -ni 'car\(s\|t\)' a.md; grep -n 'bird(s)' b.md""", "2:CART\n3:bird(s)"),
            ("a.md", FileAction.ReadPart), ("b.md", FileAction.ReadPart));
        Expect(Shell("cat a.md; cat ./A.md", "text"), ("a.md", FileAction.ReadFull));
        Expect(new("Read", Root, new NativeInput("a.md", Offset: 9, Limit: 5), new("some lines", ToolStatus.Succeeded)),
            ("a.md", FileAction.ReadPart));
        Expect(new("Grep", Root, new NativeInput(Root + "/src", Mode: "content"),
            new(@"src\Parser.cs:12:Parse(input)", ToolStatus.Succeeded)), ("src/Parser.cs", FileAction.ReadPart));
        Expect(new("Grep", Root, new NativeInput(Root + "/src/Parser.cs", Mode: "content"),
            new("12:Parse(input)", ToolStatus.Succeeded)), ("src/Parser.cs", FileAction.ReadPart));
        Expect(new("Glob", Root, new NativeInput(Root + "/src"), new(@"src\Parser.cs", ToolStatus.Succeeded)),
            ("src/Parser.cs", null));
    }

    private static void Writes()
    {
        Expect(Shell("sed -i '/^using Old;/d' Program.cs"), ("Program.cs", FileAction.WritePart));
        Expect(Shell("tool report | sed -n '/^Input/,/^Output/p'", "Input\nOutput"));
        Expect(Shell("$probe = Join-Path (Resolve-Path artifacts/probe) 'check.cmd'; Set-Content -LiteralPath $probe -Value 'echo'"),
            ("artifacts/probe/check.cmd", FileAction.WriteFull));
        Expect(Shell("$dir = (Resolve-Path artifacts/probe).Path; Set-Content -LiteralPath (Join-Path $dir 'run.cmd') -Value 'echo'"),
            ("artifacts/probe/run.cmd", FileAction.WriteFull));
        Expect(Shell("$script = (Get-Item a.cmd).FullName; Set-Content -LiteralPath $script -Value @('@echo off', ('set PATH=' + $tools))"));
        Expect(Shell("if (Test-Path a.log) { Get-Content a.log -Tail 5 }", "last line"), ("a.log", FileAction.ReadPart));
        Expect(Shell("Set-Content a.md 'text'", status: null), ("a.md", FileAction.WriteFull));
        Expect(Shell("Set-Content a.md 'text'", "Set-Content: permission denied", ToolStatus.Failed), ("a.md", null));
        Expect(Shell("$logs = 'build logs'; $proc = Start-Process -FilePath tool.exe -RedirectStandardOutput (Join-Path $logs 'out.log') -RedirectStandardError errors.log"),
            ("tool.exe", null), ("build logs/out.log", FileAction.WriteFull), ("errors.log", FileAction.WriteFull));
        Expect(Shell("Start-Process -FilePath tool.exe -RedirectStandardOutput out.log", "Start-Process: permission denied", ToolStatus.Failed),
            ("tool.exe", null), ("out.log", null));
        Expect(Shell("echo x > a.md; echo y >> a.md"), ("a.md", FileAction.WriteFull), ("a.md", FileAction.WritePart));
        Expect(Shell("Get-Content a.md | ForEach-Object { $_ -replace 'x','y' } | Set-Content a.md"), ("a.md", FileAction.WritePart));
        Expect(Shell("(Get-Content a.md) -replace 'x','y' | Set-Content a.md"), ("a.md", FileAction.WritePart));
        Expect(Shell("cp a.md b.md; mv b.md c.md; rm c.md; python ./app.py"),
            ("a.md", null), ("b.md", null), ("c.md", null), ("app.py", null));
        var input = new FileChangesInput([new("add.txt", FileChangeKind.Add), new("edit.txt", FileChangeKind.Update),
            new("remove.txt", FileChangeKind.Delete), new("old.txt", FileChangeKind.Move, "new.txt")]);
        Expect(new("apply_patch", Root, input), ("add.txt", FileAction.WriteFull), ("edit.txt", FileAction.WritePart),
            ("remove.txt", null), ("old.txt", null), ("new.txt", null));
        Expect(new("apply_patch", Root, input, new("Later error", ToolStatus.Failed, ConfirmedChanges: [input.Changes[0]])),
            ("add.txt", FileAction.WriteFull), ("edit.txt", null), ("remove.txt", null), ("old.txt", null), ("new.txt", null));
    }

    private static void Output()
    {
        const string browser = """chrome.exe --headless=new --dump-dom "file:///C:/repo/Local%20Page.html" 2>/dev/null""";
        const string dom = "<html><head></head><body><pre>result</pre></body></html>";
        Expect(Shell(browser + " | grep -A2 '<pre' | head -2", dom), ("Local Page.html", FileAction.ReadPart));
        Expect(Shell("grep -c todo notes.txt; " + browser + " | grep -A2 '<pre'", "0\n" + dom),
            ("notes.txt", null), ("Local Page.html", FileAction.ReadPart));
        Expect(Shell("cat example.html; " + browser, dom), ("example.html", FileAction.ReadFull), ("Local Page.html", null));
        Expect(Shell(browser, "Browser warning"), ("Local Page.html", null));
        Expect(Shell(browser, "<html><body>ERR_FILE_NOT_FOUND</body></html>"), ("Local Page.html", null));
        Expect(Shell(browser + " | Out-Null; cat example.html", dom), ("Local Page.html", null), ("example.html", FileAction.ReadFull));

        const string log = @"Example -> C:\repo\bin\Example.dll";
        Expect(Shell("cat build.log", log), ("build.log", FileAction.ReadFull), ("bin/Example.dll", null));
        Expect(Shell("dotnet build; Get-Content build.log", log), ("build.log", FileAction.ReadFull), ("bin/Example.dll", null));
        Expect(Shell("dotnet build | tail -n 10", log), ("bin/Example.dll", FileAction.WriteFull));
        Expect(Shell("dotnet build; false", log, ToolStatus.Failed), ("bin/Example.dll", FileAction.WriteFull));
        Expect(Shell("Get-Content build.log > copy.log; Set-Content note.txt 'checked'", log),
            ("build.log", null), ("copy.log", FileAction.WriteFull), ("note.txt", FileAction.WriteFull), ("bin/Example.dll", null));
        Expect(Shell("python -c \"print(open('build.log').read())\"", log),
            ("build.log", FileAction.ReadFull), ("bin/Example.dll", null));
        Expect(Shell("cat notes.txt; grep -rn Value docs", "notes.md:1:summary\ndocs/help.md:3:Value"),
            ("notes.txt", FileAction.ReadPart), ("docs/help.md", FileAction.ReadPart));
        Expect(Shell("cat notes.txt; grep -rn Value .", "build.cs:12:error happened\n./docs/help.md:3:Value"),
            ("notes.txt", FileAction.ReadPart), ("docs/help.md", FileAction.ReadPart));
        Expect(Shell("$lines = tool check; $lines | Select-String '^ERROR'", "ERROR Namespace Tool.Core: 3017 lines"));
        Expect(Shell("tool report | Select-String 'input'", "src/Reader.cs:4:var input = Read();"),
            ("src/Reader.cs", FileAction.ReadPart));
    }

    private static void Scripts()
    {
        const string HereString = """
            @'
            cat sample.txt
            echo changed > sample.txt
            '@ | Set-Content script.ps1
            """;
        Expect(Shell(HereString), ("script.ps1", FileAction.WriteFull));
        const string PythonEdits = """
            python - <<'PY'
            import io
            def write(path, text): open(path, 'w').write(text)
            for path in ('one.txt', 'two.txt'):
                text = io.open(path, encoding='utf-8').read()
                write(path, text.replace('old', 'new'))
            PY
            """;
        Expect(Shell(PythonEdits), ("one.txt", FileAction.WritePart), ("two.txt", FileAction.WritePart));
        const string PythonReplacements = """
            python - <<'PY'
            p = 'notes.md'
            s = open(p, encoding='utf-8').read()
            replacements = {'old': 'new', 'draft': 'final'}
            for a, b in replacements.items():
                s = s.replace(a, b)
            open(p, 'w', encoding='utf-8').write(s)
            PY
            """;
        Expect(Shell(PythonReplacements), ("notes.md", FileAction.WritePart));

        const string Numbered = """
            cd reports
            for file in summary.txt logs/*.txt; do
                echo "=== $file"
                cat -n "$file"
            done
            """;
        const string NumberedOutput = "=== summary.txt\n     1\tSummary\n=== logs/build.txt\n     1\tBuild\n" +
            "=== logs/deep/other.txt\n     1\tOther\n=== logs/empty.txt\n";
        Expect(Shell(Numbered, NumberedOutput), ("reports/summary.txt", FileAction.ReadFull),
            ("reports/logs/build.txt", FileAction.ReadFull));
        Expect(Shell(Numbered, NumberedOutput, truncated: true), ("reports/summary.txt", FileAction.ReadPart),
            ("reports/logs/build.txt", FileAction.ReadPart));
        const string InlineNumbered = """for file in *.txt; do echo "=== ${file}"; cat --number "${file}"; done""";
        Expect(Shell(InlineNumbered, "=== summary.txt\r\n     1\tSummary\r\n=== other.txt\r\n     2\tOther"),
            ("summary.txt", FileAction.ReadFull));

        const string Excerpts = """
            cd reports
            for f in incoming/*.pdf; do
                label=$(basename "$f" .pdf)
                python -P convert.py text $f text/${label}.txt
                echo "${label} $(grep -c 'PAGE' text/${label}.txt)p | $(sed -n '2,5p' text/${label}.txt | tr '\n' ' ' | cut -c1-100)"
            done
            """;
        Expect(Shell(Excerpts, "one 3p | An excerpt\ntwo 7p | Another excerpt"),
            ("reports/convert.py", null), ("reports/text/one.txt", FileAction.ReadPart), ("reports/text/two.txt", FileAction.ReadPart));
        Expect(Shell(Excerpts, "one 3p |"), ("reports/convert.py", null));
        Expect(Shell(Excerpts, "one 3p |\nRuntimeError: conversion failed", ToolStatus.Failed), ("reports/convert.py", null));
        Expect(Shell("""
            for file in notes/*.md; do
                key=$(basename "$file" .md);
                echo "$key | $(head -n 1 "$file")";
            done
            """, "example | A first line"), ("notes/example.md", FileAction.ReadPart));
        Expect(Shell("""
            for file in notes/*.md; do
                key=$(basename "$file" .md);
                echo "$key | $(cd elsewhere; head -n 1 "$file")";
            done
            """, "example | A first line"));
        Expect(Shell("cat > gen.py <<'PY'\nopen('out.json','w').write('{}')\nPY"), ("gen.py", FileAction.WriteFull));
        Expect(Shell("python gen.py"), ("gen.py", null));
        Expect(Shell("python -c \"open('out.json', 'w').write('{}')\"", status: null), ("out.json", FileAction.WriteFull));
        Expect(Shell("python -c \"open('out.json', 'a').write('{}')\""), ("out.json", FileAction.WritePart));
        Expect(Shell("python -c \"open('out.json', 'w').write('{}')\"", "Traceback", ToolStatus.Failed), ("out.json", null));
        Expect(Shell("""
            cat <<'PY' > gen.py
            from pathlib import Path
            for i in range(2):
                path = Path(f'out_{i:02d}.json')
                path.write_text('{}')
            PY
            python gen.py
            """), ("gen.py", FileAction.WriteFull), ("out_00.json", FileAction.WriteFull), ("out_01.json", FileAction.WriteFull));
        Expect(Shell("""
            cat > crop.py <<'PY'
            for path in sorted(glob.glob('frame-[0-9].png')):
                cv2.imwrite('crop-' + path, image)
                print(path)
            PY
            python crop.py
            """, "frame-1.png\nframe-2.png"),
            ("crop.py", FileAction.WriteFull));
        Expect(Shell("""
            cat > gen.py <<'PY'
            open('old.json', 'w').write('{}')
            PY
            printf 'pass' > gen.py
            python gen.py
            """), ("gen.py", FileAction.WriteFull));
        Expect(Shell("""
            python - <<'PY'
            from pathlib import Path
            p = Path('notes.md')
            text = p.read_text()
            text = text.replace('draft', 'reviewed')
            p.write_text(text)
            Path('copy.md').write_text(text)
            PY
            """), ("notes.md", FileAction.WritePart), ("copy.md", FileAction.WriteFull));
        Expect(Shell("""
            python - <<'PY'
            import re
            p = 'notes.md'
            text = open(p, encoding='utf-8').read()
            text = re.sub('draft', 'checked', text)
            end = text.index('Appendix')
            open(p, 'w').write(text[:text.index('Appendix')] + 'New appendix')
            open('copy.md', 'w').write(text[:end] + 'New appendix')
            PY
            """), ("notes.md", FileAction.WritePart), ("copy.md", FileAction.WriteFull));
        Expect(Shell("[IO.File]::WriteAllText((Join-Path (Get-Location) 'src/Main.cs'), $value)", directory: Root + "/project"),
            ("project/src/Main.cs", FileAction.WriteFull));
        Expect(Shell("""
            $p = (Resolve-Path 'src/Main.cs').Path
            $s = [IO.File]::ReadAllText($p)
            [IO.File]::WriteAllText($p, $s.Replace('old', 'new'))
            [IO.File]::WriteAllText((Join-Path (Get-Location) 'src/Copy.cs'), $s)
            """), ("src/Main.cs", FileAction.WritePart), ("src/Copy.cs", FileAction.WriteFull));
        Expect(Shell("""
            python - <<'PY'
            from pathlib import Path
            p = Path('notes.md')
            text = p.read_text()
            def replace(old, new):
                global text
                assert old in text
                text = text.replace(old, new)
            replace('draft', 'checked')
            p.write_text(text.rstrip() + '\n')
            Path('copy.md').write_text(text)
            PY
            """), ("notes.md", FileAction.WritePart), ("copy.md", FileAction.WriteFull));
        Expect(Shell("""
            python - <<'PY'
            p = 'notes.md'
            def edit(path, replacements):
                text = open(path).read()
                for old, new in replacements:
                    text = text.replace(old, new)
                open(path, 'w').write(text)
            edit(p, [('draft', 'checked'), ('''check
            this''', '''review
            this''')])
            PY
            """), ("notes.md", FileAction.WritePart));
        Expect(Shell("""
            python - <<'PY'
            p = 'notes.md'
            text = open(p).read()
            def replace():
                global text
                if False:
                    text = text.replace('draft', 'checked')
            replace()
            open(p, 'w').write('replacement')
            PY
            """), ("notes.md", FileAction.WriteFull));
    }

    private static void Transcripts()
    {
        var trace = FileActionTranscript.Read([
            """{"type":"session_meta","payload":{"cwd":"C:/repo"}}""",
            """{"type":"turn_context","payload":{"cwd":"C:/repo/docs"}}""",
            """{"type":"response_item","payload":{"type":"function_call","call_id":"c","name":"functions.exec_command","arguments":"{\"cmd\":\"cat a.md\",\"workdir\":\"C:/repo/other\",\"shell\":\"bash\",\"max_output_tokens\":20}"}}""",
            """{"type":"response_item","payload":{"type":"function_call_output","call_id":"c","output":"Chunk ID: abc\nWall time: 1 seconds\nProcess running with session ID 123\nOutput:\nfirst\n"}}""",
            """{"type":"response_item","payload":{"type":"function_call","call_id":"p","name":"write_stdin","arguments":"{\"session_id\":123,\"chars\":\"\"}"}}""",
            """{"type":"response_item","payload":{"type":"function_call_output","call_id":"p","output":"{\"output\":\"second\",\"exit_code\":0}"}}""",
            """{"type":"response_item","payload":{"type":"custom_tool_call","call_id":"w","name":"apply_patch","input":"*** Begin Patch\n*** Add File: a.md\n+text\n*** End Patch"}}"""]);
        var call = trace.Calls[0].Call;
        Equal("functions.exec_command", call.Tool, "Keep the source tool name");
        Check(call.Input is ShellInput { Shell: ShellKind.Bash, OutputLimit: 20 }, "Keep shell and output limit");
        Equal("first\nsecond", call.Result?.Output, "Join process output on the original call");
        Expect(call, ("other/a.md", FileAction.ReadFull));
        Expect(trace.Calls[1].Call);
        Expect(trace.Calls[2].Call, ("docs/a.md", FileAction.WriteFull));

        var claude = FileActionTranscript.Read([
            """{"type":"user","cwd":"C:/repo","message":{"content":"inspect"}}""",
            """{"type":"assistant","cwd":"C:/repo/docs","message":{"content":[{"type":"tool_use","id":"r","name":"Read","input":{"file_path":"a.md","offset":4,"limit":5}}]}}""",
            """{"type":"user","cwd":"C:/repo/other","message":{"content":[{"type":"tool_result","tool_use_id":"r","content":"spec"}]}}"""]);
        var read = claude.Calls.Single();
        Equal((2, 3), (read.Line, read.End), "A Claude result keeps the original request location");
        Expect(read.Call, ("docs/a.md", FileAction.ReadPart));

        var delivered = FileActionTranscript.Read([
            """{"type":"assistant","cwd":"C:/repo","message":{"content":[{"type":"tool_use","id":"i","name":"Read","input":{"file_path":"image.png"}}]}}""",
            """{"type":"user","cwd":"C:/repo","message":{"content":[{"type":"tool_result","tool_use_id":"i","content":[{"type":"image","source":{"type":"base64","media_type":"image/png","data":"AA=="}}]}]}}""",
            """{"type":"assistant","cwd":"C:/repo","message":{"content":[{"type":"tool_use","id":"b","name":"Bash","input":{"command":"cat example.md"}}]}}""",
            """{"type":"user","cwd":"C:/repo","toolUseResult":{"stdout":"Hidden tail refers to C:/repo/hidden.md","persistedOutputPath":"C:/repo/tool-result.txt"},"message":{"content":[{"type":"tool_result","tool_use_id":"b","is_error":false,"content":"<persisted-output>\nFull output saved to: C:/repo/tool-result.txt\n\nPreview:\nFirst paragraph\n...\n</persisted-output>"}]}}"""]);
        var textRead = FileActionTranscript.Read([
            """{"type":"assistant","cwd":"C:/repo","message":{"content":[{"type":"tool_use","id":"text","name":"Read","input":{"file_path":"notes.txt"}}]}}""",
            """{"type":"user","toolUseResult":{"type":"text","file":{"content":"first line","startLine":1,"numLines":1,"totalLines":1}},"message":{"content":[{"type":"tool_result","tool_use_id":"text","content":"1\tfirst line"}]}}"""]);
        Expect(textRead.Calls.Single().Call, ("notes.txt", FileAction.ReadFull));
        Expect(delivered.Calls[0].Call, ("image.png", FileAction.ReadFull));
        Expect(delivered.Calls[1].Call, ("example.md", FileAction.ReadPart), ("tool-result.txt", null));
    }

    private static void Expect(ToolCall call, params (string Path, FileAction? Action)[] expected)
    {
        var want = expected.Select(file => new RecognizedFile(file.Path.StartsWith('/') || file.Path.Contains(':')
            ? file.Path : Root + "/" + file.Path, file.Action)).ToHashSet();
        var actual = Recognize(call);
        Check(want.SetEquals(actual) && actual.Count == want.Count,
            $"Expected {string.Join(", ", want)}. Actual {string.Join(", ", actual)}.");
    }
}
