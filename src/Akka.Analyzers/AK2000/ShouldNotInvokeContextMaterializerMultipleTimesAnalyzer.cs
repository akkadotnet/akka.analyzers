// -----------------------------------------------------------------------
//  <copyright file="ShouldNotCallContextMaterializerMultipleTimes.cs" company="Akka.NET Project">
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
public sealed class ShouldNotInvokeContextMaterializerMultipleTimesAnalyzer()
    : AkkaDiagnosticAnalyzer(RuleDescriptors.Ak2002ShouldNotCallContextMaterializerMultipleTimes)
{
    public override void AnalyzeCompilation(CompilationStartAnalysisContext context, AkkaContext akkaContext)
    {
        Guard.AssertIsNotNull(context);
        Guard.AssertIsNotNull(akkaContext);

        if (!akkaContext.HasAkkaStreamsInstalled ||
            akkaContext.AkkaCore.Actor.ActorBaseType is not { } actorBaseType ||
            akkaContext.AkkaCore.Actor.IActorContextType is not { } actorContextType ||
            akkaContext.AkkaStreams.ActorMaterializerExtensions is not { } materializerExtensions)
            return;

        context.RegisterSyntaxNodeAction(ctx =>
        {
            var classDeclaration = (ClassDeclarationSyntax)ctx.Node;
            var classSymbol = ctx.SemanticModel.GetDeclaredSymbol(classDeclaration, ctx.CancellationToken);
            if (classSymbol is null || !classSymbol.IsDerivedOrImplements(actorBaseType))
                return;

            var materializerInvocationCount = 0;
            foreach (var node in classDeclaration.DescendantNodes())
            {
                if (node is not InvocationExpressionSyntax invocation)
                    continue;

                ctx.CancellationToken.ThrowIfCancellationRequested();
                if (invocation.GetInvocationName() is not (null or "Materializer"))
                    continue;

                var symbolInfo = ctx.SemanticModel.GetSymbolInfo(invocation, ctx.CancellationToken);
                if (symbolInfo.Symbol is not IMethodSymbol methodSymbol)
                    continue;

                if (!methodSymbol.IsExtensionMethod)
                    continue;
                
                var isReduced = false;
                while (methodSymbol.ReducedFrom != null)
                {
                    methodSymbol = methodSymbol.ReducedFrom;
                    isReduced = true;
                }
                
                // Check if this invocation is for the extension method Materializer()
                // defined in Akka.Streams.ActorMaterializerExtensions.
                if (!ReferenceEquals(methodSymbol, materializerExtensions.Materializer))
                    continue;

                ITypeSymbol? receiverType;
                // if it's not a reduced form, we expect that it is a static function call
                if (!isReduced)
                {
                    // In static form, the first argument is the "this" parameter and the "receiver".
                    var firstArg = invocation.ArgumentList.Arguments[0];
                    receiverType = ctx.SemanticModel.GetTypeInfo(firstArg.Expression, ctx.CancellationToken).Type;
                }
                else
                {
                    // in reduced type, the "receiver" is the accessed member type
                    if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
                        continue;

                    receiverType = ctx.SemanticModel.GetTypeInfo(memberAccess.Expression, ctx.CancellationToken).Type;
                }
                
                // If no receiver type could be determined, skip.
                if (receiverType is null)
                    continue;

                // If receiver type is not IActorContext, skip.
                // Only IActorContext (ActorCell and its brethren) is problematic
                if (!receiverType.IsDerivedOrImplements(actorContextType))
                    continue;
                
                materializerInvocationCount++;
                    
                // Report a diagnostic if more than one invocation is found.
                if (materializerInvocationCount > 1)
                {
                    var diagnostic = Diagnostic.Create(
                        RuleDescriptors.Ak2002ShouldNotCallContextMaterializerMultipleTimes,
                        invocation.GetLocation());
                    ctx.ReportDiagnostic(diagnostic);
                }
            }
        }, SyntaxKind.ClassDeclaration);
    }
}