// @implements code-health, quality-checks
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace ArchitectureRadar.Core.Sources;

internal sealed class FunctionReader(string path, SourceText text, SemanticModel semantic, HashSet<int> slocLines)
{
    private readonly Dictionary<SyntaxNode, string> ids = [];
    private readonly Dictionary<string, int> occurrences = new(StringComparer.Ordinal);

    public Function[] ReadAll(SyntaxNode root)
    {
        var results = new List<Function>();
        foreach (var node in root.DescendantNodes())
        {
            if (Body(node) is { } body)
                results.Add(Read(node, body));
        }
        return results.ToArray();
    }

    private Function Read(SyntaxNode node, SyntaxNode body)
    {
        var method = node is AnonymousFunctionExpressionSyntax ? null : semantic.GetDeclaredSymbol(node) as IMethodSymbol;
        var owner = node.Ancestors().FirstOrDefault(ids.ContainsKey);
        var member = method is null && owner is null ? MemberSymbol(node) : null;
        var name = method?.Name ?? (node is AnonymousFunctionExpressionSyntax ? "lambda" : "get");
        var parentId = owner is not null ? ids[owner] : member?.GetDocumentationCommentId();
        var id = UniqueId(method?.GetDocumentationCommentId() ?? $"{parentId}/{name}");
        ids.Add(node, id);
        var location = new Location(path, text.Lines.GetLineFromPosition(node.SpanStart).LineNumber + 1);
        return new Function(id, Label(node, method, name), location, SourceAnalysis.Namespace(node),
            Sloc(node), ParameterCount(node, method, member), CognitiveComplexity.Count(body));
    }

    private ISymbol? MemberSymbol(SyntaxNode node) =>
        node.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() is { } member ? semantic.GetDeclaredSymbol(member) : null;

    private string UniqueId(string key)
    {
        var count = occurrences.GetValueOrDefault(key);
        occurrences[key] = count + 1;
        return count == 0 ? key : $"{key}#{count + 1}";
    }

    private static string Label(SyntaxNode node, IMethodSymbol? method, string name)
    {
        var typeName = method?.ContainingType?.Name ??
            node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText;
        return $"{(typeName is null ? "" : typeName + ".")}{name}";
    }

    private int Sloc(SyntaxNode node)
    {
        var first = text.Lines.GetLineFromPosition(node.SpanStart).LineNumber;
        var last = text.Lines.GetLineFromPosition(node.Span.End - 1).LineNumber;
        return Enumerable.Range(first, last - first + 1).Count(slocLines.Contains);
    }

    private static SyntaxNode? Body(SyntaxNode node) => node switch
    {
        BaseMethodDeclarationSyntax method => (SyntaxNode?)method.Body ?? method.ExpressionBody?.Expression,
        LocalFunctionStatementSyntax local => (SyntaxNode?)local.Body ?? local.ExpressionBody?.Expression,
        AccessorDeclarationSyntax accessor => (SyntaxNode?)accessor.Body ?? accessor.ExpressionBody?.Expression,
        AnonymousFunctionExpressionSyntax anonymous => anonymous.Body,
        ArrowExpressionClauseSyntax arrow when arrow.Parent is PropertyDeclarationSyntax or IndexerDeclarationSyntax => arrow.Expression,
        _ => null
    };

    private static int ParameterCount(SyntaxNode node, IMethodSymbol? method, ISymbol? owner) => node switch
    {
        SimpleLambdaExpressionSyntax => 1,
        ParenthesizedLambdaExpressionSyntax lambda => lambda.ParameterList.Parameters.Count,
        AnonymousMethodExpressionSyntax anonymous => anonymous.ParameterList?.Parameters.Count ?? 0,
        ArrowExpressionClauseSyntax when owner is IPropertySymbol property => property.Parameters.Length,
        _ => method?.Parameters.Length ?? 0
    };
}
