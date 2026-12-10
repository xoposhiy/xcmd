// @tests agent-session-file-actions
using Xcmd.Core.SessionFileActions;

namespace Xcmd.Probe.Infrastructure;

internal static class FileActionFixture
{
    internal const string Root = "C:/repo";
    internal const string InvalidReadList = "Get-Content docs/inspector-{files,cost}.md";
    internal const string InvalidReadOperand = "Get-Content src/Inspector{Header}.cs";
    internal const string PartialRead = "Get-Content 'docs/{draft}.md'; Write-Error 'Later failure'";
    internal const string ParserError = """
        ParserError:
        Line |
           2 | Get-Content docs/inspector-{files,cost}.md
             |                                  ~
             | Missing argument in parameter list.
        """;
    internal const string BindingError = """
        Get-Content:
        Line |
           2 | Get-Content src/Inspector{Header}.cs
             | ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~
             | A positional parameter cannot be found that accepts argument '$null'.
        """;
    internal const string PartialReadOutput = """
        Draft content
        Write-Error:
        Line |
           3 | Write-Error 'Later failure'
             | ~~~~~~~~~~~~~~~~~~~~~~~~~~~
             | Later failure
        """;

    internal static FileActionCall Shell(int line, string command, string output = "", bool ok = true) =>
        new(line, line, line, "Bash", Root) { Command = command, Output = output, Succeeded = ok };
    internal static FileActionCall Change(int line, string kind, string path, string destination = "") =>
        new(line, line, line, "FileChange", Root) { Changes = [new(path, kind, destination)] };
    internal static FileActionBlock[] Analyze(params FileActionCall[] calls) => new FileActionSession(Root).Analyze(calls).ToArray();
}
