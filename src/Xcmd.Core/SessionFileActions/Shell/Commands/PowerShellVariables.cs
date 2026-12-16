// @implements agent-session-file-actions
using System.Text.RegularExpressions;

namespace Xcmd.Core.SessionFileActions.Shell.Commands;

// PowerShell variables that hold literal paths, and path expressions built from them.
internal sealed class PowerShellVariables
{
    public const string ArgumentPattern = """(?:'[^']*'|"[^"]*"|\$[\w:.]+|[\w./\\:-]+)""";
    private readonly Dictionary<string, string?> values = new(StringComparer.OrdinalIgnoreCase);

    // Joins the words of a `(Join-Path ...)` or another expression argument that the shell tokenizer split apart.
    public static IEnumerable<string> GroupPathExpressions(IEnumerable<string> arguments)
    {
        List<string>? expression = null;
        var depth = 0;
        foreach (var argument in arguments)
        {
            if (expression == null && !argument.StartsWith('('))
            {
                yield return argument;
                continue;
            }
            expression ??= [];
            expression.Add(argument.Any(char.IsWhiteSpace) ? "'" + argument + "'" : argument);
            depth += argument.Count(character => character == '(') - argument.Count(character => character == ')');
            if (depth > 0)
                continue;
            yield return string.Join(' ', expression);
            expression = null;
            depth = 0;
        }
    }

    public PowerShellVariables Copy()
    {
        var copy = new PowerShellVariables();
        foreach (var value in values)
            copy.values[value.Key] = value.Value;
        return copy;
    }

    public void Set(string name, string? value) => values[name] = value;

    // Binds the words after `$name =` in a parsed command.
    public void Assign(string name, string[] words, string directory) => values[name] = words switch
    {
        [var literal] => Expand(literal, directory),
        [var command, var parent, var child] when command.Equals("Join-Path", StringComparison.OrdinalIgnoreCase) =>
            JoinPath(parent, child, directory),
        _ => PathExpression(string.Join(' ', words), directory)
    };

    // Binds the source text after `$name =` in a script line.
    public void AssignExpression(string name, string expression, string directory) =>
        values[name] = PathExpression(expression, directory);

    public string? Expand(string text, string directory)
    {
        text = text.Trim();
        if (TryExpandSpecialExpression(text, directory, out var special))
            return special;
        text = UnwrapPathExpression(text);
        var command = text.StartsWith('(') && text.EndsWith(')');
        if (command)
            text = text[1..^1].Trim();
        if (TryJoinPathExpression(text, directory, out var joined))
            return joined;
        if (TryExpandDirectValue(text, command, out var direct))
            return direct;
        return ExpandVariables(text.Trim('"'));
    }

    private static string UnwrapPathExpression(string text)
    {
        var created = Regex.Match(text, @"^\(New-Item -ItemType Directory -Path (\(Join-Path .+\))\)\.FullName$", RegexOptions.IgnoreCase);
        if (created.Success)
            text = created.Groups[1].Value;
        var resolved = Regex.Match(text, @"^\(\s*(?:Resolve-Path|Convert-Path)\s+(?:-(?:Literal)?Path\s+)?(" + ArgumentPattern + @")\s*\)(?:\.Path)?$", RegexOptions.IgnoreCase);
        return resolved.Success ? resolved.Groups[1].Value : text;
    }

    private static bool TryExpandSpecialExpression(string text, string directory, out string? value)
    {
        if (Regex.IsMatch(text, @"^\(\s*Get-Location\s*\)(?:\.Path)?$", RegexOptions.IgnoreCase))
            value = directory;
        else if (Regex.IsMatch(text, @"^\(\[(?:System\.)?IO\.Path\]::GetTempPath\(\)\)$", RegexOptions.IgnoreCase))
            value = "%TEMP%";
        else
        {
            value = null;
            return false;
        }
        return true;
    }

    private static bool TryExpandDirectValue(string text, bool command, out string? value)
    {
        if (text.StartsWith('\'') && text.EndsWith('\''))
            value = text.Trim('\'');
        else if (command && !text.StartsWith('"') || text.StartsWith('('))
            value = null;
        else
        {
            value = null;
            return false;
        }
        return true;
    }

    private bool TryJoinPathExpression(string text, string directory, out string? value)
    {
        var join = Regex.Match(text, @"^Join-Path\s+(.+?)\s+(" + ArgumentPattern + ")$", RegexOptions.IgnoreCase);
        if (!join.Success)
        {
            value = null;
            return false;
        }
        value = JoinPath(join.Groups[1].Value, join.Groups[2].Value, directory);
        return true;
    }

    private string? ExpandVariables(string text)
    {
        var result = Regex.Replace(text, @"\$\{([\w:.]+)\}|\$([\w:.]+)", m =>
        {
            var name = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            return name.StartsWith("env:", StringComparison.OrdinalIgnoreCase) ? "%" + name[4..].ToUpperInvariant() + "%" : values.GetValueOrDefault(name) ?? "$";
        });
        return result.Contains('$') ? null : result;
    }

    private string? JoinPath(string parent, string child, string directory)
    {
        var root = Expand(parent, directory);
        var name = Expand(child, directory);
        return root == null || name == null ? null : root.TrimEnd('/', '\\') + "/" + name;
    }

    private string? PathExpression(string expression, string directory)
    {
        if (Regex.IsMatch(expression, @"^(?:\(?Join-Path\b|\((?:Get-Location|New-Item|Resolve-Path|Convert-Path|\[(?:System\.)?IO\.Path\]))", RegexOptions.IgnoreCase) ||
            Regex.IsMatch(expression, """^(?:'[^']*'|"[^"]*")$""") ||
            !expression.Any(char.IsWhiteSpace))
            return Expand(expression, directory);
        return null;
    }
}
