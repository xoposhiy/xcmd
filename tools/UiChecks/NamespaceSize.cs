// @implements quality-checks
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace UiChecks;

internal static class NamespaceSize
{
    private const int WarningLimit = 1000;
    private const int ErrorLimit = 1500;
    private static readonly Dictionary<string, int> ExistingLimits = new(StringComparer.Ordinal)
    {
        ["Xcmd.Desktop.Workspace"] = 2730,
    };

    public static int Check(string root)
    {
        var files = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs",
            new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Where(file => !Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Where(file => !file.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) &&
                !file.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase));
        var totals = files.SelectMany(file => CountLines(File.ReadAllText(file)))
            .GroupBy(group => group.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Sum(file => file.Value), StringComparer.Ordinal);
        if (totals.Count == 0) throw new InvalidOperationException("Namespace size requires production C# sources.");

        var passed = true;
        foreach (var (name, count) in totals.Where(pair => pair.Value > WarningLimit).OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var limit = ExistingLimits.GetValueOrDefault(name, ErrorLimit);
            var fits = count <= limit;
            Console.WriteLine($"{(fits ? "WARN" : "ERROR")} Namespace {name}: {count} nonblank lines (warning above {WarningLimit}, limit {limit}).");
            passed &= fits;
        }

        foreach (var name in ExistingLimits.Keys.Where(name => totals.GetValueOrDefault(name) <= ErrorLimit))
        {
            Console.WriteLine($"ERROR Remove the resolved size exception for {name}.");
            passed = false;
        }

        if (passed) Console.WriteLine($"PASS namespace size ({totals.Count} namespaces)");
        return passed ? 0 : 1;
    }

    internal static Dictionary<string, int> CountLines(string source)
    {
        const string global = "<global>";
        var tree = CSharpSyntaxTree.ParseText(source);
        var lines = tree.GetText().Lines;
        var declarations = tree.GetRoot().DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().ToArray();
        var names = new string?[lines.Count];
        foreach (var declaration in declarations)
        {
            var name = string.Join(".", declaration.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Append(declaration)
                .Select(part => string.Concat(part.Name.DescendantTokens().Select(token => token.ValueText))));
            var span = lines.GetLinePositionSpan(declaration.Span);
            Array.Fill(names, name, span.Start.Line, span.End.Line - span.Start.Line + 1);
        }

        // Charge file headers and shared using directives to the first declared namespace.
        var first = names.FirstOrDefault(name => name != null) ?? global;
        var root = (CompilationUnitSyntax)tree.GetRoot();
        foreach (var member in root.Members.Where(member => member is not BaseNamespaceDeclarationSyntax))
        {
            var span = lines.GetLinePositionSpan(member.Span);
            Array.Fill(names, global, span.Start.Line, span.End.Line - span.Start.Line + 1);
        }

        return lines.Where(line => !string.IsNullOrWhiteSpace(line.ToString()))
            .GroupBy(line => names[line.LineNumber] ?? first, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
    }
}
