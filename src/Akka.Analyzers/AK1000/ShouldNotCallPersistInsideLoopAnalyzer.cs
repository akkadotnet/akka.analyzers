// -----------------------------------------------------------------------
//  <copyright file="ShouldNotCallPersistInsideLoop.cs" company="Akka.NET Project">
//      Copyright (C) 2013-2024 .NET Foundation <https://github.com/akkadotnet/akka.net>
//  </copyright>
// -----------------------------------------------------------------------

using Akka.Analyzers.Context;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Akka.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class ShouldNotCallPersistInsideLoopAnalyzer(): AkkaDiagnosticAnalyzer(RuleDescriptors.Ak1006ShouldNotUsePersistInsideLoop)
{
    public override void AnalyzeCompilation(CompilationStartAnalysisContext context, AkkaContext akkaContext)
    {
        Guard.AssertIsNotNull(context);
        Guard.AssertIsNotNull(akkaContext);
        
        if (!akkaContext.HasAkkaPersistenceInstalled)
            return;

        context.RegisterSyntaxNodeAction(ctx =>
        {
            var invocationExpression = (InvocationExpressionSyntax)ctx.Node;
            if (invocationExpression.GetInvocationName() is not (null or "Persist" or "PersistAsync"))
                return;

            var loop = FindEnclosingLoop(invocationExpression);
            if (loop is null)
                return;

            if (ctx.SemanticModel.GetSymbolInfo(invocationExpression.Expression, ctx.CancellationToken).Symbol is not IMethodSymbol methodInvocationSymbol)
                return;

            var eventsourced = akkaContext.AkkaPersistence.Eventsourced;
            if (!methodInvocationSymbol.MatchesAny(eventsourced.Persist) &&
                !methodInvocationSymbol.MatchesAny(eventsourced.PersistAsync))
                return;

            // Preserve one report per enclosing loop, including nested loops.
            var methodName = methodInvocationSymbol.Name;
            var replacementName = methodName == "PersistAsync" ? "PersistAllAsync" : "PersistAll";
            while (loop != null)
            {
                ctx.ReportDiagnostic(Diagnostic.Create(
                    RuleDescriptors.Ak1006ShouldNotUsePersistInsideLoop,
                    invocationExpression.GetLocation(), methodName, replacementName));
                loop = FindEnclosingLoop(loop);
            }
        }, SyntaxKind.InvocationExpression);
    }

    private static SyntaxNode? FindEnclosingLoop(SyntaxNode node)
    {
        for (var parent = node.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is ForStatementSyntax or WhileStatementSyntax or DoStatementSyntax or ForEachStatementSyntax)
                return parent;
        }

        return null;
    }
}