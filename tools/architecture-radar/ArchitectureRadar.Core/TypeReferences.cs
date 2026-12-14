// @implements quality-checks
using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace ArchitectureRadar.Core;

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
                Record(symbol, node.SpanStart);
                break;
            case ImplicitObjectCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax or CollectionExpressionSyntax or
                PredefinedTypeSyntax or CastExpressionSyntax:
                var info = semantic.GetTypeInfo(node);
                RecordType(info.Type ?? info.ConvertedType, node.SpanStart);
                break;
            case VariableDeclaratorSyntax variable when semantic.GetDeclaredSymbol(variable) is ILocalSymbol:
                LocalNames.Add(variable.Identifier.SpanStart);
                break;
            case SingleVariableDesignationSyntax variable:
                LocalNames.Add(variable.Identifier.SpanStart);
                break;
            case ForEachStatementSyntax loop:
                LocalNames.Add(loop.Identifier.SpanStart);
                break;
            case CatchDeclarationSyntax caught when !caught.Identifier.IsKind(SyntaxKind.None):
                LocalNames.Add(caught.Identifier.SpanStart);
                break;
            case FromClauseSyntax from:
                LocalNames.Add(from.Identifier.SpanStart);
                break;
            case LetClauseSyntax let:
                LocalNames.Add(let.Identifier.SpanStart);
                break;
            case JoinClauseSyntax join:
                LocalNames.Add(join.Identifier.SpanStart);
                break;
            case JoinIntoClauseSyntax into:
                LocalNames.Add(into.Identifier.SpanStart);
                break;
            case QueryContinuationSyntax continuation:
                LocalNames.Add(continuation.Identifier.SpanStart);
                break;
        }
    }

    private void Record(ISymbol? symbol, int position)
    {
        switch (symbol)
        {
            case ITypeSymbol type:
                RecordType(type, position);
                break;
            case IMethodSymbol method:
                RecordType((method.ReducedFrom ?? method).ContainingType, position);
                foreach (var argument in method.TypeArguments)
                    RecordType(argument, position);
                RecordType(method.ReturnType, position);
                break;
            case IPropertySymbol property:
                RecordType(property.ContainingType, position);
                RecordType(property.Type, position);
                break;
            case IFieldSymbol field:
                RecordType(field.ContainingType, position);
                RecordType(field.Type, position);
                break;
            case IEventSymbol @event:
                RecordType(@event.ContainingType, position);
                RecordType(@event.Type, position);
                break;
            case ILocalSymbol local:
                RecordType(local.Type, position);
                break;
            case IParameterSymbol parameter:
                RecordType(parameter.Type, position);
                break;
        }
    }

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
