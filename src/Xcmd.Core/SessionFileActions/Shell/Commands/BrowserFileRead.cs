// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Commands;

internal static class BrowserFileRead
{
    private static readonly Regex Document = new(@"^[ \t]*<html(?:[ \t>]|$)",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string? FindTarget(ShellCommand command, List<ShellCommand> commands, ShellResult result)
    {
        var executable = command.Name.Replace('\\', '/').Split('/')[^1];
        if (!executable.Equals("chrome", StringComparison.OrdinalIgnoreCase) &&
            !executable.Equals("chrome.exe", StringComparison.OrdinalIgnoreCase))
            return null;
        if (!command.Args.Contains("--dump-dom") ||
            !command.Args.Any(arg => arg == "--headless" || arg.StartsWith("--headless=", StringComparison.Ordinal)))
            return null;

        var urls = command.Args.Where(arg => !arg.StartsWith('-') && arg.Contains("://", StringComparison.Ordinal)).Take(2).ToArray();
        if (urls is not [var file] || !Uri.TryCreate(file, UriKind.Absolute, out var uri) ||
            !uri.IsFile || !file.StartsWith("file:///", StringComparison.OrdinalIgnoreCase) || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            return null;

        if (!OwnsDocumentOutput(commands, commands.IndexOf(command)) ||
            !Document.IsMatch(result.Output) ||
            result.Output.Contains("chrome-error://", StringComparison.OrdinalIgnoreCase) ||
            result.Output.Contains("ERR_FILE_NOT_FOUND", StringComparison.Ordinal))
            return null;

        return result.ClassifyRead(command, file, wholeFile: false) == FileAction.ReadPart ? file : null;
    }

    private static bool OwnsDocumentOutput(List<ShellCommand> commands, int browser)
    {
        // Earlier stages can report counts or numbered matches. The final pipeline can only filter the DOM.
        var earlier = commands.Take(browser);
        var later = commands.Skip(browser + 1);
        return (browser == 0 || commands[browser - 1].Separator != "|") &&
            earlier.Where((_, index) => !ShellPipes.FiltersPreviousOutput(commands, index)).All(PrecedesDocument) &&
            commands.Skip(browser).SkipLast(1).All(stage => stage.Separator == "|") &&
            later.All(FiltersDocument);
    }

    private static bool PrecedesDocument(ShellCommand command) =>
        command.Is("sed") && command.Args.Contains("-i") ||
        command.Is("grep") && command.Args.Length > 0 && command.Args[0] is "-c" or "-n";

    private static bool FiltersDocument(ShellCommand command) =>
        ShellPipes.IsOutputFilter(command) ||
        command.Is("grep") && command.Args is [var pattern] && !pattern.StartsWith('-') ||
        command.Is("grep") && command.Args is [var context, var query] && !query.StartsWith('-') &&
        context.Length > 2 && context[..2] is "-A" or "-B" or "-C" && context[2..].All(char.IsAsciiDigit);
}
