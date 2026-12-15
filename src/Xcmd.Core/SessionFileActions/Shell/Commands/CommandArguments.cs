// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Commands;

// Positional values of a command line, without options, option values and redirections.
internal static class CommandArguments
{
    private static readonly Regex Redirect = new(@"^\d?>>?$");
    private static readonly HashSet<string> OptionsWithValue = new(StringComparer.OrdinalIgnoreCase)
    {
        "-encoding", "-totalcount", "-tail", "-delimiter", "-readcount", "-head",
        "--lines", "--bytes", "-e", "--regexp", "-itemtype", "-pattern",
        "-erroraction", "-warningaction", "-informationaction", "-progressaction", "-pathtype",
        "-errorvariable", "-warningvariable", "-informationvariable", "-outvariable",
        "-value", "-filter", "-include", "-exclude"
    };

    public static bool IsRedirect(string argument) => Redirect.IsMatch(argument);

    public static bool IsExplicitPath(string value) => value.StartsWith("./") || value.StartsWith(@".\") ||
        value.StartsWith("../") || value.StartsWith(@"..\") || value.StartsWith("~/") ||
        RecordedPaths.IsAbsolute(value.Replace('\\', '/')) || value.StartsWith("file:///");

    // Positional values that can name a file after PowerShell variables are expanded.
    public static IEnumerable<string> FileOperands(ShellCommand c, PowerShellVariables? variables = null)
    {
        var args = PositionalValues(c);
        foreach (var raw in variables == null ? args : PowerShellVariables.GroupPathExpressions(args))
        {
            var value = variables == null ? raw : variables.Expand(raw, c.Directory);
            if (value is { Length: > 0 } && !value.StartsWith('$') && !int.TryParse(value, out _) &&
                value.IndexOfAny(['(', ')', '*', '|', '?', '=', '<', '>']) < 0)
                yield return value;
        }
    }

    public static IEnumerable<string> PositionalValues(ShellCommand c)
    {
        var state = new ArgumentState(c);
        foreach (var raw in c.Args)
            if (state.IsPositional(raw))
                yield return raw;
    }

    private sealed class ArgumentState(ShellCommand command)
    {
        private bool skip;
        private bool optionsEnded;
        // An option value such as `-Value @('a', ('b' + $c))` spans words until its parentheses close.
        private int openValue;

        public bool IsPositional(string raw)
        {
            if (openValue > 0)
            {
                openValue += ParenthesisBalance(raw);
                return false;
            }
            if (skip)
            {
                skip = false;
                if (raw.StartsWith('(') || raw.StartsWith("@("))
                    openValue = Math.Max(0, ParenthesisBalance(raw));
                return false;
            }
            if (raw == "--" && !optionsEnded)
            {
                optionsEnded = true;
                return false;
            }
            if (IsRedirect(raw) || !optionsEnded && TakesValue(command, raw))
            {
                skip = true;
                return false;
            }
            return optionsEnded || !raw.StartsWith('-');
        }
    }

    private static int ParenthesisBalance(string word) => word.Count(character => character == '(') - word.Count(character => character == ')');

    private static bool TakesValue(ShellCommand c, string arg) => OptionsWithValue.Contains(arg) ||
        c.Is("head", "tail") && arg is "-n" or "-c" ||
        c.Is("rg", "grep") && arg is "-A" or "-B" or "-C" or "-g" or "--glob" or "-t" or "--type" or "-T" or "--type-not" or "-m" or "--max-count" ||
        c.Is("select-string", "sls") && arg.Equals("-Context", StringComparison.OrdinalIgnoreCase);
}
