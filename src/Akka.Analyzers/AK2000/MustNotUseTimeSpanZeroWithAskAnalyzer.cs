// -----------------------------------------------------------------------
//  <copyright file="MustNotUseTimeSpanZeroWithAskAnalyzer.cs" company="Akka.NET Project">
//      Copyright (C) 2013-2024 .NET Foundation <https://github.com/akkadotnet/akka.net>
// </copyright>
// -----------------------------------------------------------------------

using Akka.Analyzers.Context;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Akka.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class MustNotUseTimeSpanZeroWithAskAnalyzer()
    : AkkaDiagnosticAnalyzer(RuleDescriptors.Ak2000DoNotUseZeroTimeoutWithAsk)
{
    public override void AnalyzeCompilation(CompilationStartAnalysisContext context, AkkaContext akkaContext)
    {
        Guard.AssertIsNotNull(context);
        Guard.AssertIsNotNull(akkaContext);

        context.RegisterSyntaxNodeAction(static ctx =>
        {
            var invocationExpr = (InvocationExpressionSyntax)ctx.Node;
            if (invocationExpr.GetInvocationName() is not (null or "Ask"))
                return;

            if (ctx.SemanticModel.GetSymbolInfo(invocationExpr, ctx.CancellationToken).Symbol is not IMethodSymbol { Name: "Ask" } method ||
                !HasNullableTimeSpanParameter(method))
                return;

            foreach (var argument in invocationExpr.ArgumentList.Arguments)
            {
                var expression = argument.Expression;
                if (expression is not (MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Zero" } or IdentifierNameSyntax))
                    continue;

                var type = ctx.SemanticModel.GetTypeInfo(expression, ctx.CancellationToken).Type;
                if (!IsTimeSpan(type))
                    continue;

                if (expression is IdentifierNameSyntax identifier)
                {
                    var symbol = ctx.SemanticModel.GetSymbolInfo(identifier, ctx.CancellationToken).Symbol;
                    if (symbol is not ILocalSymbol { HasConstantValue: true, ConstantValue: TimeSpan value } || value != TimeSpan.Zero)
                        continue;
                }

                ctx.ReportDiagnostic(Diagnostic.Create(RuleDescriptors.Ak2000DoNotUseZeroTimeoutWithAsk, argument.GetLocation()));
            }
        }, SyntaxKind.InvocationExpression);
    }

    private static bool HasNullableTimeSpanParameter(IMethodSymbol method)
    {
        foreach (var parameter in method.Parameters)
        {
            if (parameter.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable &&
                IsTimeSpan(nullable.TypeArguments[0]))
                return true;
        }

        return false;
    }

    private static bool IsTimeSpan(ITypeSymbol? type) => type is INamedTypeSymbol
    {
        Name: nameof(TimeSpan),
        TypeKind: TypeKind.Struct,
        Arity: 0,
        ContainingType: null,
        ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true }
    };
}