// -----------------------------------------------------------------------
//  <copyright file="MustNotUseIWithTimersInPreRestartAnalyzer.cs" company="Akka.NET Project">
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
public class MustNotUseIWithTimersInPreRestartAnalyzer(): AkkaDiagnosticAnalyzer(RuleDescriptors.Ak1007MustNotUseIWithTimersInPreRestart)
{
    public override void AnalyzeCompilation(CompilationStartAnalysisContext context, AkkaContext akkaContext)
    {
        Guard.AssertIsNotNull(context);
        Guard.AssertIsNotNull(akkaContext);
        
        context.RegisterSyntaxNodeAction(ctx =>
        {
            var invocationExpr = (InvocationExpressionSyntax)ctx.Node;
            if (invocationExpr.GetInvocationName() is not (null or "StartPeriodicTimer" or "StartSingleTimer"))
                return;

            var methodDeclaration = invocationExpr.FirstAncestorOrSelf<MethodDeclarationSyntax>();
            if (methodDeclaration is null || methodDeclaration.Identifier.ValueText is not ("PreRestart" or "AroundPreRestart"))
                return;

            var semanticModel = ctx.SemanticModel;
            if (semanticModel.GetSymbolInfo(invocationExpr, ctx.CancellationToken).Symbol is not IMethodSymbol methodInvocationSymbol)
                return;
            
            // Invocation expression must be either `ITimerScheduler.StartPeriodicTimer()` or `ITimerScheduler.StartSingleTimer()`
            var iWithTimers = akkaContext.AkkaCore.Actor.ITimerScheduler;
            if (!methodInvocationSymbol.MatchesAny(iWithTimers.StartPeriodicTimer) &&
                !methodInvocationSymbol.MatchesAny(iWithTimers.StartSingleTimer))
                return;
            
            var methodDeclarationSymbol = semanticModel.GetDeclaredSymbol(methodDeclaration, ctx.CancellationToken);
            var actorBase = akkaContext.AkkaCore.Actor.ActorBase;
            var restartMethod = methodDeclaration.Identifier.ValueText == "PreRestart"
                ? actorBase.PreRestart
                : actorBase.AroundPreRestart;
            if (methodDeclarationSymbol is null || restartMethod is null || !methodDeclarationSymbol.Overrides(restartMethod))
                return;

            var diagnostic = Diagnostic.Create(
                descriptor: RuleDescriptors.Ak1007MustNotUseIWithTimersInPreRestart, 
                location: invocationExpr.GetLocation(),
                messageArgs: [methodInvocationSymbol.Name, methodDeclarationSymbol.Name]);
            ctx.ReportDiagnostic(diagnostic);

        }, SyntaxKind.InvocationExpression);
    }
}