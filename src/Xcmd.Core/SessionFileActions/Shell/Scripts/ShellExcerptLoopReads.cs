// @implements agent-session-file-actions
using System.Text.RegularExpressions;
using Xcmd.Core.SessionFileActions.Model;
using Xcmd.Core.SessionFileActions.Shell.Parsing;

namespace Xcmd.Core.SessionFileActions.Shell.Scripts;

// Bash loops that print a file name and an excerpt, such as echo "$name | $(head -n 3 $f)".
internal static class ShellExcerptLoopReads
{
    private sealed record LoopContext(Match Loop, string Directory);
    private sealed record ExcerptPlan(Match Format, string Prefix, string Suffix, string Directory);
    private const int MaxFiles = 256;
    private const RegexOptions Options = RegexOptions.IgnorePatternWhitespace | RegexOptions.NonBacktracking;
    private static readonly Regex Loop = new("""
        \A\s*
        (?:cd[ \t]+(?<directory>'[^'\r\n]+'|"[^"\r\n]+"|[\w./:-]+)[ \t]*(?:;|&&|\r?\n)\s*)?
        for[ \t]+(?<item>\w+)[ \t]+in[ \t]+(?<folder>[\w./-]*/)?\*(?<extension>\.[\w-]+)
        [ \t]*(?:;|\r?\n)\s*do\s+
        (?<name>\w+)=\$\([ \t]*basename[ \t]+(?<argument>"?\$(?:\w+|\{\w+\})"?)
        [ \t]+(?<suffix>\.[\w-]+)[ \t]*\)[ \t]*(?:;|\r?\n)\s*
        (?:(?<prepare>(?:python3?|py)[ \t]+[\w./$\{\} \t-]+)[ \t]*(?:;|\r?\n)\s*)?
        echo[ \t]+"(?<format>[^\r\n]+)"[ \t]*(?:;|\r?\n)\s*done\s*;?\s*\z
        """, Options);
    private static readonly Regex Format = new("""
        \A(?<key>\$(?:\w+|\{\w+\}))[ \t]+
        (?:\$\((?<count>grep[ \t]+-c[ \t]+[^()\r\n]+)\)(?<unit>[a-zA-Z]{0,8})[ \t]+)?
        \|[ \t]+\$\((?<excerpt>[^()\r\n]+)\)\z
        """, Options);
    private static readonly Regex PathTemplate = new(
        """\A(?<prefix>[\w./-]*)\$(?<name>\w+|\{\w+\})(?<suffix>[\w./-]*)\z""",
        RegexOptions.NonBacktracking);
    private static readonly Regex CharacterFilter = new(
        """\A[ \t]*tr[ \t]+'\\n'[ \t]+' '[ \t]*\z""", RegexOptions.NonBacktracking);

    public static List<RecognizedFile> Recognize(ShellInput input, ShellResult result, RecordedPaths paths)
    {
        if (ReadLoop(input, result, paths) is not { } context)
            return [];
        var format = Format.Match(Value(context.Loop, "format"));
        if (!format.Success || Variable(Value(format, "key")) != Value(context.Loop, "name"))
            return [];
        var target = ExcerptTarget(Value(format, "excerpt"), context.Directory, paths);
        if (target == null || !TryTemplate(target, context.Loop, out var prefix, out var suffix))
            return [];
        if (!MatchesTarget(Value(format, "count"), target, context.Directory, paths) ||
            !MatchesTarget(Value(context.Loop, "prepare"), target, context.Directory, paths))
            return [];

        return RecognizeRows(result.Output, new(format, prefix, suffix, context.Directory), paths);
    }

    private static LoopContext? ReadLoop(ShellInput input, ShellResult result, RecordedPaths paths)
    {
        if (input.Shell is not (null or ShellKind.Bash) || result.DiagnosticOnly || !ShellSyntax.HasOutput(result.Output))
            return null;
        var loop = Loop.Match(input.Command);
        if (!loop.Success || Value(loop, "extension") != Value(loop, "suffix") || Value(loop, "item") == Value(loop, "name") ||
            Variable(Value(loop, "argument")) != Value(loop, "item"))
            return null;
        var directory = paths.WorkingDirectory;
        if (loop.Groups["directory"].Success)
            directory = paths.Resolve(Value(loop, "directory"), directory) ?? "";
        return new(loop, directory);
    }

    private static List<RecognizedFile> RecognizeRows(string output, ExcerptPlan plan, RecordedPaths paths)
    {
        var unit = Value(plan.Format, "unit");
        var counter = plan.Format.Groups["count"].Success ? @"\d+" + unit + @"[ \t]+" : "";
        var row = new Regex(@"\A(?<id>[a-zA-Z0-9][\w.-]*)[ \t]+" + counter + @"\|[ \t]+\S",
            RegexOptions.NonBacktracking);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // An unrelated output line can mean that the displayed rows came from another command.
        var ids = lines.Select(line => Value(row.Match(line), "id")).Distinct().Take(MaxFiles + 1).ToArray();
        if (ids.Length > MaxFiles || ids.Contains(""))
            return [];
        return ids.Select(id => paths.ToRecognizedFile(plan.Prefix + id + plan.Suffix, FileAction.ReadPart, plan.Directory))
            .OfType<RecognizedFile>().ToList();
    }

    private static string? ExcerptTarget(string excerpt, string directory, RecordedPaths paths)
    {
        if (excerpt.IndexOfAny([';', '&', '<', '>', '`']) >= 0)
            return null;
        var parts = excerpt.Split('|');
        var reader = ShellSyntax.Parse(parts[0], directory, paths);
        if (reader is not [var command] || command.Separator.Length > 0 || !parts.Skip(1).All(IsFilter))
            return null;
        return command.Name switch
        {
            "sed" when command.Args is ["-n", var range, var path] &&
                Regex.IsMatch(range, @"\A[1-9]\d*(?:,[1-9]\d*)?p\z") => path,
            "head" or "tail" when command.Args is ["-n" or "-c", var count, var path] &&
                uint.TryParse(count, out var length) && length > 0 => path,
            _ => null,
        };

        bool IsFilter(string part) => CharacterFilter.IsMatch(part) ||
            ShellSyntax.Parse(part, directory, paths) is [var filter] &&
            filter.Separator.Length == 0 && filter.Is("sed", "cut", "head", "tail") && ShellPipes.IsOutputFilter(filter);
    }

    private static bool TryTemplate(string target, Match loop, out string prefix, out string suffix)
    {
        var template = PathTemplate.Match(target);
        var name = Value(template, "name").Trim('{', '}');
        var source = name == Value(loop, "item") && Value(template, "prefix") == "" && Value(template, "suffix") == "";
        prefix = source ? Value(loop, "folder") : Value(template, "prefix");
        suffix = source ? Value(loop, "extension") : Value(template, "suffix");
        return template.Success && (source || name == Value(loop, "name")) && RecordedPaths.LooksLikeFile(prefix + "id" + suffix);
    }

    private static bool MatchesTarget(string command, string target, string directory, RecordedPaths paths) =>
        command.Length == 0 || ShellSyntax.Parse(command, directory, paths) is [var parsed] &&
        parsed.Separator.Length == 0 && parsed.Args.LastOrDefault() == target;

    private static string Variable(string word) => word.Trim('"').TrimStart('$').Trim('{', '}');
    private static string Value(Match match, string name) => match.Groups[name].Value;
}
