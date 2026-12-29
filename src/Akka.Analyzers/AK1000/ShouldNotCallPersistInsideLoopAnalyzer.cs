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

            if (ctx.SemanticModel.GetSymbolInfo(invocationExpression.Expression, ctx.CancellationToken).Symbol is not IMethodSymbol methodInvocationSymbol)
                return;

            var eventsourced = akkaContext.AkkaPersistence.Eventsourced;
            if (!methodInvocationSymbol.MatchesAny(eventsourced.Persist) &&
                !methodInvocationSymbol.MatchesAny(eventsourced.PersistAsync))
                return;

            // Traverse up the parent nodes to see if any of them are loops
            var parent = invocationExpression.Parent;
            while (parent != null)
            {
                if (parent is ForStatementSyntax or WhileStatementSyntax or DoStatementSyntax or ForEachStatementSyntax)
                {
                    // If found, report a diagnostic
                    var methodName = methodInvocationSymbol.Name;
                    var replacementName = methodName.EndsWith("Async", StringComparison.InvariantCulture) 
                        ? "PersistAllAsync" : "PersistAll";
                    var diagnostic = Diagnostic.Create(
                        descriptor: RuleDescriptors.Ak1006ShouldNotUsePersistInsideLoop, 
                        location: invocationExpression.GetLocation(),
                        methodName,
                        replacementName);
                    ctx.ReportDiagnostic(diagnostic);
                }
                parent = parent.Parent;
            }
        }, SyntaxKind.InvocationExpression);
    }
}