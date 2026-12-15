// @implements code-health, quality-checks
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ArchitectureRadar.Core.Sources;

internal sealed class CognitiveComplexity : CSharpSyntaxWalker
{
    private int depth;
    private int score;

    public static int Count(SyntaxNode body)
    {
        var walker = new CognitiveComplexity();
        walker.Visit(body);
        return walker.score;
    }

    public override void Visit(SyntaxNode? node)
    {
        if (node is null or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)
            return;
        if (IsBoolean(node))
        {
            SyntaxKind previous = SyntaxKind.None;
            VisitBoolean(node, ref previous);
            return;
        }

        if (node is IfStatementSyntax conditional)
        {
            VisitIf(conditional);
            return;
        }

        if (node is ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax or
            SwitchStatementSyntax or SwitchExpressionSyntax or CatchClauseSyntax or ConditionalExpressionSyntax)
        {
            score += 1 + depth++;
            base.Visit(node);
            depth--;
            return;
        }

        if (node is GotoStatementSyntax or ContinueStatementSyntax || node is BreakStatementSyntax && LeavesLoop(node))
            score++;
        base.Visit(node);
    }

    private static bool LeavesLoop(SyntaxNode jump) =>
        jump.Ancestors().FirstOrDefault(node => node is SwitchStatementSyntax or ForStatementSyntax or
            CommonForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax) is not SwitchStatementSyntax;

    private void VisitIf(IfStatementSyntax node)
    {
        score += node.Parent is ElseClauseSyntax ? 1 : 1 + depth;
        Visit(node.Condition);
        depth++;
        Visit(node.Statement);
        depth--;
        if (node.Else?.Statement is IfStatementSyntax next)
        {
            Visit(next);
        }
        else if (node.Else is { } alternative)
        {
            score++;
            depth++;
            Visit(alternative.Statement);
            depth--;
        }
    }

    private static bool IsBoolean(SyntaxNode node) => node.Kind() is
        SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.AndPattern or SyntaxKind.OrPattern;

    private void VisitBoolean(SyntaxNode node, ref SyntaxKind previous)
    {
        switch (node)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                VisitBoolean(parenthesized.Expression, ref previous);
                return;
            case ParenthesizedPatternSyntax pattern:
                VisitBoolean(pattern.Pattern, ref previous);
                return;
            case BinaryExpressionSyntax expression when IsBoolean(node):
                VisitOperands(expression.Left, expression.Right, node.Kind(), ref previous);
                return;
            case BinaryPatternSyntax pattern when IsBoolean(node):
                VisitOperands(pattern.Left, pattern.Right, node.Kind(), ref previous);
                return;
            default:
                Visit(node);
                return;
        }
    }

    private void VisitOperands(SyntaxNode left, SyntaxNode right, SyntaxKind kind, ref SyntaxKind previous)
    {
        VisitBoolean(left, ref previous);
        if (previous != kind)
            score++;
        previous = kind;
        VisitBoolean(right, ref previous);
    }
}
