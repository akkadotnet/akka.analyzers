// -----------------------------------------------------------------------
//  <copyright file="MustNotUseVoidAsyncDelegateInReceiveOrCommandAnalyzer.cs" company="Akka.NET Project">
//      Copyright (C) 2013-2025 .NET Foundation <https://github.com/akkadotnet/akka.net>
//  </copyright>
// -----------------------------------------------------------------------

using Akka.Analyzers.Context;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Akka.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class MustNotUseVoidAsyncDelegateInReceivePersistentActorCommandAnalyzer()
    : AkkaDiagnosticAnalyzer(RuleDescriptors.Ak2005MustNotUseVoidAsyncDelegateInReceivePersistentActorCommand)
{
    public override void AnalyzeCompilation(CompilationStartAnalysisContext context, AkkaContext akkaContext)
    {
        Guard.AssertIsNotNull(context);
        Guard.AssertIsNotNull(akkaContext);

        if (!akkaContext.HasAkkaPersistenceInstalled)
            return;

        context.RegisterSyntaxNodeAction(ctx =>
        {
            var inv = (InvocationExpressionSyntax)ctx.Node;
            if (inv.GetInvocationName() is not (null or "Command"))
                return;

            if (ctx.SemanticModel.GetSymbolInfo(inv.Expression, ctx.CancellationToken).Symbol is not IMethodSymbol method)
                return;

            if (method.IsGenericMethod)
                method = method.OriginalDefinition;
            
            if (!akkaContext.AkkaPersistence.ReceivePersistentActor.Command.Contains(method, SymbolEqualityComparer.Default))
                return;
            
            var actionSymbol = ctx.Compilation.GetTypeByMetadataName("System.Action`1");
            
            var index = 0;
            foreach (var p in method.Parameters)
            {
                if(ReferenceEquals(p.Type.OriginalDefinition, actionSymbol))
                    break;
                index++;
            }
            
            if(index >= method.Parameters.Length)
                return;
            
            var argExpr = inv.ArgumentList.Arguments[index].Expression;

            // async lambda?
            if (argExpr is LambdaExpressionSyntax lam && lam.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword))
            {
                ctx.ReportDiagnostic(Diagnostic.Create(RuleDescriptors.Ak2005MustNotUseVoidAsyncDelegateInReceivePersistentActorCommand, lam.GetLocation()));
                return;
            }
            // async anonymous method?
            if (argExpr is AnonymousMethodExpressionSyntax anon && anon.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword))
            {
                ctx.ReportDiagnostic(Diagnostic.Create(RuleDescriptors.Ak2005MustNotUseVoidAsyncDelegateInReceivePersistentActorCommand, anon.GetLocation()));
                return;
            }
            // method‐group: look up symbol
            if (ctx.SemanticModel.GetSymbolInfo(argExpr, ctx.CancellationToken).Symbol is IMethodSymbol { IsAsync: true, ReturnsVoid: true })
            {
                ctx.ReportDiagnostic(Diagnostic.Create(RuleDescriptors.Ak2005MustNotUseVoidAsyncDelegateInReceivePersistentActorCommand, argExpr.GetLocation()));
            }
        }, SyntaxKind.InvocationExpression);
    }
}