// @implements quality-checks
using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace ArchitectureRadar.Core.Sources;

internal sealed class TypeReferences(string path, SemanticModel semantic, SourceText text,
    ConcurrentDictionary<INamedTypeSymbol, TypeId> identities) : CSharpSyntaxWalker
{
    private string currentNamespace = SourceAnalysis.Global;
    private INamedTypeSymbol? currentType;

    public HashSet<TypeId> Types { get; } = [];
    public HashSet<TypeUse> Uses { get; } = [];
    public HashSet<int> LocalNames { get; } = [];

    public override void VisitCompilationUnit(CompilationUnitSyntax node)
    {
        foreach (var attribute in node.AttributeLists)
            Visit(attribute);
        foreach (var member in node.Members)
            Visit(member);
    }

    public override void Visit(SyntaxNode? node)
    {
        if (node is null)
            return;
        if (node is BaseNamespaceDeclarationSyntax declaration)
        {
            var previous = currentNamespace;
            currentNamespace = SourceAnalysis.Namespace(declaration.Name);
            foreach (var member in declaration.Members)
                Visit(member);
            currentNamespace = previous;
            return;
        }
        if (node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax &&
            semantic.GetDeclaredSymbol(node) is INamedTypeSymbol declared)
        {
            var previous = currentType;
            currentType = declared.OriginalDefinition;
            Types.Add(Id(currentType));
            base.Visit(node);
            currentType = previous;
            return;
        }

        ReadUse(node);
        base.Visit(node);
    }

    private void ReadUse(SyntaxNode node)
    {
        switch (node)
        {
            case IdentifierNameSyntax or GenericNameSyntax or AttributeSyntax:
                var symbol = semantic.GetSymbolInfo(node).Symbol;
                if (symbol is ILocalSymbol or IRangeVariableSymbol)
                    LocalNames.Add(node.SpanStart);
                foreach (var type in ReferencedTypes(symbol))
                    RecordType(type, node.SpanStart);
                break;
            case ImplicitObjectCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax or CollectionExpressionSyntax or
                PredefinedTypeSyntax or CastExpressionSyntax:
                var info = semantic.GetTypeInfo(node);
                RecordType(info.Type ?? info.ConvertedType, node.SpanStart);
                break;
            default:
                if (LocalName(node) is { } name)
                    LocalNames.Add(name.SpanStart);
                break;
        }
    }

    private SyntaxToken? LocalName(SyntaxNode node) => node switch
    {
        VariableDeclaratorSyntax variable when semantic.GetDeclaredSymbol(variable) is ILocalSymbol => variable.Identifier,
        SingleVariableDesignationSyntax variable => variable.Identifier,
        ForEachStatementSyntax loop => loop.Identifier,
        CatchDeclarationSyntax caught when !caught.Identifier.IsKind(SyntaxKind.None) => caught.Identifier,
        FromClauseSyntax from => from.Identifier,
        LetClauseSyntax let => let.Identifier,
        JoinClauseSyntax join => join.Identifier,
        JoinIntoClauseSyntax into => into.Identifier,
        QueryContinuationSyntax continuation => continuation.Identifier,
        _ => null
    };

    private static IEnumerable<ITypeSymbol?> ReferencedTypes(ISymbol? symbol) => symbol switch
    {
        ITypeSymbol type => [type],
        IMethodSymbol method => [(method.ReducedFrom ?? method).ContainingType, .. method.TypeArguments, method.ReturnType],
        IPropertySymbol property => [property.ContainingType, property.Type],
        IFieldSymbol field => [field.ContainingType, field.Type],
        IEventSymbol @event => [@event.ContainingType, @event.Type],
        ILocalSymbol local => [local.Type],
        IParameterSymbol parameter => [parameter.Type],
        _ => []
    };

    private void RecordType(ITypeSymbol? type, int position)
    {
        switch (type)
        {
            case INamedTypeSymbol named when named.TypeKind != TypeKind.Error && !named.IsAnonymousType:
                var definition = named.OriginalDefinition;
                if (!SymbolEqualityComparer.Default.Equals(definition, currentType))
                {
                    var line = text.Lines.GetLineFromPosition(position).LineNumber + 1;
                    Uses.Add(new TypeUse(currentNamespace, Id(definition), new Location(path, line)));
                }
                foreach (var argument in named.TypeArguments)
                    RecordType(argument, position);
                break;
            case IArrayTypeSymbol array:
                RecordType(array.ElementType, position);
                break;
            case IPointerTypeSymbol pointer:
                RecordType(pointer.PointedAtType, position);
                break;
            case IFunctionPointerTypeSymbol pointer:
                RecordType(pointer.Signature.ReturnType, position);
                foreach (var parameter in pointer.Signature.Parameters)
                    RecordType(parameter.Type, position);
                break;
        }
    }

    private TypeId Id(INamedTypeSymbol symbol) => identities.GetOrAdd(symbol, static type =>
        new TypeId(type.ContainingAssembly.Identity.ToString(), type.GetDocumentationCommentId() ?? type.ToDisplayString(),
            SourceAnalysis.Name(type.ContainingNamespace)));
}
