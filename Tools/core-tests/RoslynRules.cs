// RoslynRules — shared Roslyn AST inspection helpers for structural invariants, symbol absence, string literal checks,
// and statement ordering across CoreTests. Shares the syntax tree cache with RoslynScene.
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class RoslynRules
{
    internal static CompilationUnitSyntax Parse(string relPath) => RoslynScene.Parse(relPath);
    internal static CompilationUnitSyntax ParseFullPath(string fullPath) => RoslynScene.ParseFullPath(fullPath);

    internal static MethodDeclarationSyntax FindMethod(SyntaxNode root, string methodName, string className = null, int paramCount = -1)
    {
        var hits = root.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m => m.Identifier.ValueText == methodName)
            .Where(m => string.IsNullOrEmpty(className) || (m.Parent is TypeDeclarationSyntax t && t.Identifier.ValueText == className))
            .Where(m => paramCount < 0 || m.ParameterList.Parameters.Count == paramCount)
            .ToList();
        if (hits.Count != 1)
            throw new InvalidOperationException($"RoslynRules.FindMethod({className ?? "*"}.{methodName}, params={paramCount}): expected 1 match, got {hits.Count}");
        return hits[0];
    }

    internal static string Compact(SyntaxNode node)
        => string.Concat(node.DescendantTokens().Select(t => t.Text));

    internal static bool MatchesCall(InvocationExpressionSyntax inv, string target)
    {
        int dot = target.LastIndexOf('.');
        if (dot > 0)
        {
            if (!(inv.Expression is MemberAccessExpressionSyntax ma)) return false;
            string right = target.Substring(dot + 1);
            if (ma.Name.Identifier.ValueText != right) return false;
            string left = target.Substring(0, dot);
            string expr = Compact(ma.Expression);
            return expr == left || expr.EndsWith("." + left, StringComparison.Ordinal);
        }
        if (inv.Expression is IdentifierNameSyntax id) return id.Identifier.ValueText == target;
        if (inv.Expression is MemberAccessExpressionSyntax m) return m.Name.Identifier.ValueText == target;
        return false;
    }

    internal static bool HasCall(SyntaxNode node, string target)
        => node.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(inv => MatchesCall(inv, target));

    internal static int CountCalls(SyntaxNode node, string target)
        => node.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Count(inv => MatchesCall(inv, target));

    internal static int CallSpan(SyntaxNode node, string target)
    {
        var hit = node.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().FirstOrDefault(inv => MatchesCall(inv, target));
        return hit == null ? -1 : hit.SpanStart;
    }

    internal static bool HasCallWithArg(SyntaxNode node, string target, int argIndex, string expectedExpr)
    {
        string want = Compact(SyntaxFactory.ParseExpression(expectedExpr));
        foreach (var inv in node.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
        {
            if (!MatchesCall(inv, target)) continue;
            var args = inv.ArgumentList?.Arguments;
            if (args == null || argIndex < 0 || argIndex >= args.Value.Count) continue;
            if (Compact(args.Value[argIndex].Expression) == want) return true;
        }
        return false;
    }

    internal static bool MatchesMemberAccess(MemberAccessExpressionSyntax ma, string expr)
    {
        if (expr.StartsWith(".", StringComparison.Ordinal))
            return ma.Name.Identifier.ValueText == expr.Substring(1);
        int dot = expr.LastIndexOf('.');
        if (dot <= 0) return ma.Name.Identifier.ValueText == expr;
        string right = expr.Substring(dot + 1);
        if (ma.Name.Identifier.ValueText != right) return false;
        string left = expr.Substring(0, dot);
        string lhs = Compact(ma.Expression);
        return lhs == left || lhs.EndsWith("." + left, StringComparison.Ordinal);
    }

    internal static bool HasMemberAccess(SyntaxNode node, string expr)
    {
        if (node.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Any(ma => MatchesMemberAccess(ma, expr))) return true;
        if (expr.StartsWith(".", StringComparison.Ordinal))
        {
            string name = expr.Substring(1);
            if (node.DescendantNodesAndSelf().OfType<MemberBindingExpressionSyntax>().Any(mb => mb.Name.Identifier.ValueText == name)) return true;
        }
        return false;
    }

    internal static int CountMemberAccess(SyntaxNode node, string expr)
    {
        int n = node.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Count(ma => MatchesMemberAccess(ma, expr));
        if (expr.StartsWith(".", StringComparison.Ordinal))
        {
            string name = expr.Substring(1);
            n += node.DescendantNodesAndSelf().OfType<MemberBindingExpressionSyntax>().Count(mb => mb.Name.Identifier.ValueText == name);
        }
        return n;
    }

    internal static int MemberAccessSpan(SyntaxNode node, string expr)
    {
        var hit = node.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().FirstOrDefault(ma => MatchesMemberAccess(ma, expr));
        return hit == null ? -1 : hit.SpanStart;
    }

    internal static bool HasAssignmentTo(SyntaxNode node, string target)
    {
        foreach (var assign in node.DescendantNodesAndSelf().OfType<AssignmentExpressionSyntax>())
        {
            string lhs = Compact(assign.Left);
            if (lhs == target || lhs.EndsWith("." + target, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    internal static int CountAssignmentsTo(SyntaxNode node, string target)
    {
        int n = 0;
        foreach (var assign in node.DescendantNodesAndSelf().OfType<AssignmentExpressionSyntax>())
        {
            string lhs = Compact(assign.Left);
            if (lhs == target || lhs.EndsWith("." + target, StringComparison.Ordinal)) n++;
        }
        return n;
    }

    // Checks both references (IdentifierNameSyntax) and declarations (fields, methods, properties, types, parameters).
    internal static bool HasIdentifier(SyntaxNode root, string name)
    {
        foreach (var node in root.DescendantNodesAndSelf())
        {
            if (node is IdentifierNameSyntax id && id.Identifier.ValueText == name) return true;
            if (node is VariableDeclaratorSyntax v && v.Identifier.ValueText == name) return true;
            if (node is MethodDeclarationSyntax m && m.Identifier.ValueText == name) return true;
            if (node is PropertyDeclarationSyntax p && p.Identifier.ValueText == name) return true;
            if (node is BaseTypeDeclarationSyntax t && t.Identifier.ValueText == name) return true;
            if (node is ParameterSyntax pr && pr.Identifier.ValueText == name) return true;
        }
        return false;
    }

    // Inspects actual string literal tokens and interpolated string text chunks only (never comments or identifiers).
    internal static bool HasStringLiteral(SyntaxNode node, string text, bool substring = true)
    {
        foreach (var n in node.DescendantNodesAndSelf())
        {
            string val = null;
            if (n is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.StringLiteralExpression))
                val = lit.Token.ValueText;
            else if (n is InterpolatedStringTextSyntax ist)
                val = ist.TextToken.ValueText;
            if (val == null) continue;
            if (substring ? val.Contains(text) : val == text) return true;
        }
        return false;
    }

    internal static bool HasStringLiteralMatching(SyntaxNode node, Func<string, bool> predicate)
    {
        foreach (var n in node.DescendantNodesAndSelf())
        {
            string val = null;
            if (n is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.StringLiteralExpression))
                val = lit.Token.ValueText;
            else if (n is InterpolatedStringTextSyntax ist)
                val = ist.TextToken.ValueText;
            if (val != null && predicate(val)) return true;
        }
        return false;
    }

    internal static bool OrderOk(SyntaxNode node, params Func<SyntaxNode, int>[] findSpans)
    {
        int prev = -1;
        foreach (var find in findSpans)
        {
            int cur = find(node);
            if (cur < 0 || cur <= prev) return false;
            prev = cur;
        }
        return true;
    }
}
