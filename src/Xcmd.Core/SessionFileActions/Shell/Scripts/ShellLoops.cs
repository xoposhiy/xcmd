// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Scripts;

internal sealed record ShellIteration(string OutputPath, string[] Invocation, bool Read);

internal static class ShellLoops
{
    private const int MaxIterations = 256;
    private static readonly Regex Quoted = new("'[^']*'|\"[^\"]*\"|(?m:^\\s*#.*$)");
    private static readonly Regex Conditional = new(@"(?:^|[;&\n])\s*(?:if|while|case|exit|return|cd|pushd|popd)\b|\|\|");
    private static readonly Regex For = new(@"(?:^|[;&\n])\s*for\s+(\w+)\s+in\s+([\w. -]+);\s*do\s+([\w./-]+(?:\s+[\w./{}$-]+)*)\s*>\s*([\w./{}$-]+)\s*(?:&|;)\s*done\b");
    private static readonly Regex Cat = new(@"^\s*;\s*(?:wait\s*;\s*)?cat\s+([\w./?*-]+)\s*$");

    public static IEnumerable<ShellIteration> Iterations(string command, string output)
    {
        var shell = Quoted.Replace(ShellSyntax.RemoveHereDocuments(command), m => new string(' ', m.Length));
        var loop = For.Match(shell);
        if (!loop.Success || Conditional.IsMatch(shell))
            yield break;
        var variable = loop.Groups[1].Value;
        var token = new Regex(@"\$\{" + variable + @"\}|\$" + variable + @"\b");
        var tail = Cat.Match(shell[(loop.Index + loop.Length)..]);
        var read = tail.Success && ShellSyntax.HasOutput(output) && !output.StartsWith("cat:");
        var pattern = "^" + Regex.Escape(tail.Groups[1].Value).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
        var words = loop.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > MaxIterations)
            yield break;
        foreach (var word in words)
        {
            var template = loop.Groups[4].Value;
            var path = token.Replace(template, _ => word);
            var invocation = token.Replace(loop.Groups[3].Value, _ => word).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (path == template || path.Contains('$'))
                path = "";
            yield return new(path, invocation, read && Regex.IsMatch(path, pattern));
        }
    }
}
