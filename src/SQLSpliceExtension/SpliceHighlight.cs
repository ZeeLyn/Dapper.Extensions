using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace SQLSpliceExtension
{
    internal static class SpliceHighlight
    {
        private static readonly Regex RegularStringBraces = new Regex(
            @"\\(?:u[0-9a-fA-F]{4}|U[0-9a-fA-F]{8}|x[0-9a-fA-F]{1,4}|.)|[{}]");
        private static readonly Regex LiteralBraces = new Regex("[{}]");
        // Resolve the syntax kind from the host so older Visual Studio versions can still load the extension.
        private static readonly SyntaxKind CollectionExpressionKind = Enum.TryParse("CollectionExpression", out SyntaxKind collectionKind)
            ? collectionKind : SyntaxKind.None;

        internal static IEnumerable<InvocationExpressionSyntax> FindCalls(SyntaxNode root, int position)
        {
            if (root == null || position < root.FullSpan.Start || position > root.FullSpan.End)
                return Enumerable.Empty<InvocationExpressionSyntax>();

            var token = position == root.FullSpan.End ? root.GetLastToken(includeZeroWidth: true) : root.FindToken(position);
            var adjacent = position == token.SpanStart ? token.GetPreviousToken() : token;
            return token.Parent.AncestorsAndSelf()
                .Concat(adjacent == token || adjacent.Parent == null
                    ? Enumerable.Empty<SyntaxNode>()
                    : adjacent.Parent.AncestorsAndSelf())
                .OfType<ArgumentListSyntax>()
                .Where(list => list.OpenParenToken.Span.End <= position && position <= list.CloseParenToken.SpanStart)
                .Select(list => list.Parent)
                .OfType<InvocationExpressionSyntax>()
                .Where(call => (call.Expression as MemberAccessExpressionSyntax)?.Name.Identifier.ValueText == "Splice"
                    || (call.Expression as IdentifierNameSyntax)?.Identifier.ValueText == "Splice")
                .Distinct()
                .OrderBy(call => call.Span.Length);
        }

        internal static TextSpan? FindSpan(IEnumerable<InvocationExpressionSyntax> calls, SemanticModel model,
            int position, CancellationToken cancellationToken)
        {
            if (model == null)
                return null;

            foreach (var call in calls)
            {
                var arguments = call.ArgumentList.Arguments;
                var index = IndexAt(arguments, position);
                var info = model.GetSymbolInfo(call, cancellationToken);
                var method = info.Symbol as IMethodSymbol;
                if (method == null)
                {
                    var candidates = info.CandidateSymbols.OfType<IMethodSymbol>().ToArray();
                    if (candidates.Length == 0 || candidates.Any(candidate => !IsSplice(candidate)))
                        continue;

                    // When typing an incomplete call, use the separator overload only if there is a char argument.
                    var separator = arguments.Any(argument => argument.NameColon?.Name.Identifier.ValueText == "elseSplitChar")
                        || candidates.Any(candidate =>
                        {
                            var separatorIndex = candidate.ReducedFrom == null ? 1 : 0;
                            return separatorIndex < arguments.Count && arguments[separatorIndex].NameColon == null
                                && model.GetTypeInfo(arguments[separatorIndex].Expression, cancellationToken).Type?.SpecialType
                                    == SpecialType.System_Char;
                        });
                    method = candidates.FirstOrDefault(candidate => candidate.Parameters.Any(p => p.Name == "elseSplitChar") == separator);
                }
                if (!IsSplice(method))
                    continue;

                var conditionIndex = index - (method.Parameters.Length - 1);
                if (index < arguments.Count)
                {
                    var argument = arguments[index];
                    var name = argument.NameColon?.Name.Identifier.ValueText;
                    if (name != null)
                        conditionIndex = name == "conditions" ? 0 : -1;
                    if (conditionIndex < 0)
                        return null;

                    var expression = Unwrap(argument.Expression);
                    var initializer = (expression as ArrayCreationExpressionSyntax)?.Initializer
                        ?? (expression as ImplicitArrayCreationExpressionSyntax)?.Initializer;
                    if (initializer != null)
                    {
                        if (position < initializer.OpenBraceToken.Span.End || position > initializer.CloseBraceToken.SpanStart)
                            return null;
                        conditionIndex = IndexAt(initializer.Expressions, position);
                    }
                    else if (expression.IsKind(CollectionExpressionKind))
                    {
                        conditionIndex = CollectionConditionIndex(expression, position);
                    }
                    else if (model.GetTypeInfo(expression, cancellationToken).ConvertedType is IArrayTypeSymbol)
                    {
                        return null;
                    }
                }
                if (conditionIndex < 0)
                    return null;

                var sql = method.ReducedFrom != null
                    ? (call.Expression as MemberAccessExpressionSyntax)?.Expression
                    : (arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == "sql")
                        ?? arguments.FirstOrDefault(a => a.NameColon == null))?.Expression;
                // shortcut: map one literal in this document, extend source mapping if composed templates need highlights
                var literal = Unwrap(sql) as LiteralExpressionSyntax;
                if (literal == null && sql != null && model.GetConstantValue(sql, cancellationToken).HasValue)
                {
                    var declaration = model.GetSymbolInfo(Unwrap(sql), cancellationToken).Symbol?.DeclaringSyntaxReferences.FirstOrDefault();
                    if (declaration?.SyntaxTree == call.SyntaxTree
                        && declaration.GetSyntax(cancellationToken) is VariableDeclaratorSyntax variable)
                    {
                        literal = Unwrap(variable.Initializer?.Value) as LiteralExpressionSyntax;
                    }
                }
                return literal != null && literal.IsKind(SyntaxKind.StringLiteralExpression)
                    ? FindFragment(literal.Token, conditionIndex)
                    : null;
            }
            return null;
        }

        private static bool IsSplice(IMethodSymbol method)
        {
            var definition = method?.ReducedFrom ?? method;
            return definition != null && definition.IsExtensionMethod
                && definition.ContainingType.Name == "SqlExtensions"
                && definition.ContainingNamespace.ToDisplayString() == "Dapper.Extensions"
                && definition.Parameters.LastOrDefault()?.IsParams == true;
        }

        private static ExpressionSyntax Unwrap(ExpressionSyntax expression)
        {
            while (expression is ParenthesizedExpressionSyntax parentheses)
                expression = parentheses.Expression;
            return expression;
        }

        private static int IndexAt<T>(SeparatedSyntaxList<T> list, int position) where T : SyntaxNode
            => list.GetSeparators().TakeWhile(separator => separator.SpanStart < position).Count();

        private static int CollectionConditionIndex(ExpressionSyntax collection, int position)
        {
            if (position < collection.GetFirstToken().Span.End || position > collection.GetLastToken(includeZeroWidth: true).SpanStart)
                return -1;

            var index = 0;
            foreach (var child in collection.ChildNodesAndTokens())
            {
                if (child.IsKind(SyntaxKind.CommaToken))
                {
                    if (child.SpanStart >= position)
                        break;
                    index++;
                }
                // shortcut: stop at a spread whose length may be unknown, handle it if static spread sizes are needed
                else if (child.AsNode()?.GetFirstToken().IsKind(SyntaxKind.DotDotToken) == true)
                {
                    return -1;
                }
            }
            return index;
        }

        private static TextSpan? FindFragment(SyntaxToken token, int index)
        {
            var text = token.Text;
            var regular = text.StartsWith("\"", StringComparison.Ordinal)
                && !text.StartsWith("\"\"\"", StringComparison.Ordinal);
            var start = -1;
            foreach (Match match in (regular ? RegularStringBraces : LiteralBraces).Matches(text))
            {
                var brace = match.Value[0];
                if (brace == '\\')
                {
                    if (match.Length <= 2 || !uint.TryParse(match.Value.Substring(2), NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture, out var escaped) || (escaped != '{' && escaped != '}'))
                        continue;
                    brace = (char)escaped;
                }

                if (start < 0 && brace == '{')
                    start = match.Index;
                if (start < 0 || brace != '}')
                    continue;
                if (index-- == 0)
                    return TextSpan.FromBounds(token.SpanStart + start, token.SpanStart + match.Index + match.Length);
                start = -1;
            }
            return null;
        }
    }
}
