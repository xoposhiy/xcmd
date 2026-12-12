// @tests agent-session-file-actions
using Xcmd.Core.SessionFileActions;
using Xcmd.Core.SessionFileActions.Model;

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

    internal static ToolCall Shell(string command, string? output = null, ToolStatus? status = ToolStatus.Succeeded,
        bool truncated = false, string? directory = Root) =>
        new("exec_command", directory, new ShellInput(command),
            output == null && status == null ? null : new(output, status, truncated));

    internal static IReadOnlyList<RecognizedFile> Recognize(ToolCall call) => FileActionRecognizer.Recognize(call);
}
