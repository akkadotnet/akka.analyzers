// -----------------------------------------------------------------------
//  <copyright file="MustNotAwaitGracefulShutdownInsideReceive.cs" company="Akka.NET Project">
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
public class MustNotAwaitGracefulStopInsideReceiveAsyncAnalyzer()
    : AkkaDiagnosticAnalyzer(RuleDescriptors.Ak1002DoNotAwaitOnGracefulStop)
{
    public override void AnalyzeCompilation(CompilationStartAnalysisContext context, AkkaContext akkaContext)
    {
        Guard.AssertIsNotNull(context);
        Guard.AssertIsNotNull(akkaContext);

        context.RegisterSyntaxNodeAction(ctx =>
        {
            var awaitExpression = (AwaitExpressionSyntax)ctx.Node;
            if (awaitExpression.Expression is not InvocationExpressionSyntax invocationExpr ||
                invocationExpr.GetInvocationName() is not (null or "GracefulStop"))
                return;

            var semanticModel = ctx.SemanticModel;
            var akkaCore = akkaContext.AkkaCore;
            
            if (semanticModel.GetSymbolInfo(invocationExpr.Expression, ctx.CancellationToken).Symbol is not IMethodSymbol methodSymbol)
                return;
            
            // Unfold reduced extension method to its original method
            methodSymbol = methodSymbol.ReducedFrom ?? methodSymbol;
            
            // Method must be one of the GracefulStop() extension methods
            var refSymbols = akkaCore.Actor.GracefulStopSupportSupport.GracefulStop;
            if (!refSymbols.ContainsReference(methodSymbol))
                return;

            // Ensure called within ReceiveAsync<T> or ReceiveAnyAsync lambda expression
            if (!invocationExpr.IsInsideReceiveAsyncLambda(semanticModel, akkaCore))
                return;

            // Ensure method is accessing ActorBase.Self or ActorContext.Self
            if(!invocationExpr.IsAccessingActorSelf(semanticModel, akkaCore))
               return;
            
            var diagnostic = Diagnostic.Create(RuleDescriptors.Ak1002DoNotAwaitOnGracefulStop, awaitExpression.GetLocation());
            ctx.ReportDiagnostic(diagnostic);
        }, SyntaxKind.AwaitExpression);
    }
}