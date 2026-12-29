// -----------------------------------------------------------------------
//  <copyright file="MustNotUseAutomaticallyHandledMessagesInsideMessageExtractorAnalyzer.cs" company="Akka.NET Project">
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
public class MustNotUseAutomaticallyHandledMessagesInsideMessageExtractorAnalyzer()
    : AkkaDiagnosticAnalyzer(RuleDescriptors.Ak2001DoNotUseAutomaticallyHandledMessagesInShardMessageExtractor)
{
    private static readonly Version RelevantVersion = new(1, 5, 15, 0);
    
    protected override bool ShouldAnalyze(AkkaContext akkaContext)
    {
        Guard.AssertIsNotNull(akkaContext);
        
        // Akka.Cluster.Sharding has to be installed and the version of it used has to be greater than or equal to v1.5.15
        return akkaContext.HasAkkaClusterShardingInstalled && akkaContext.AkkaClusterSharding.Version >= RelevantVersion;
    }

    public override void AnalyzeCompilation(CompilationStartAnalysisContext context, AkkaContext akkaContext)
    {
        Guard.AssertIsNotNull(context);
        Guard.AssertIsNotNull(akkaContext);

        if (akkaContext.AkkaClusterSharding.IMessageExtractorType is { } extractor &&
            extractor.GetMembers().Any(static m => m is IMethodSymbol { Name: "EntityMessage" or "EntityId" }))
        {
            context.RegisterSyntaxNodeAction(ctx =>
            {
                var method = (MethodDeclarationSyntax)ctx.Node;
                // A partial type can declare its base class or interfaces in another file.
                if (method.Parent is TypeDeclarationSyntax { BaseList: null } type &&
                    !type.Modifiers.Any(SyntaxKind.PartialKeyword))
                    return;

                var symbol = ctx.SemanticModel.GetDeclaredSymbol(method, ctx.CancellationToken);
                if (symbol is null || !symbol.ContainingType.AllInterfaces.Contains(extractor, SymbolEqualityComparer.Default))
                    return;

                // Check every method of the extractor, including helpers, once per declaration.
                AnalyzePatterns(method, ctx, akkaContext);
            }, SyntaxKind.MethodDeclaration);
        }

        var factory = context.Compilation.GetTypeByMetadataName("Akka.Cluster.Sharding.HashCodeMessageExtractor");
        if (factory is null)
            return;

        context.RegisterSyntaxNodeAction(ctx =>
        {
            var invocation = (InvocationExpressionSyntax)ctx.Node;
            if (invocation.GetInvocationName() is not (null or "Create"))
                return;

            var checkedFactory = false;
            foreach (var argument in invocation.ArgumentList.Arguments)
            {
                if (argument.Expression is not LambdaExpressionSyntax lambda)
                    continue;

                if (!checkedFactory)
                {
                    if (ctx.SemanticModel.GetSymbolInfo(invocation, ctx.CancellationToken).Symbol is not
                            IMethodSymbol { IsStatic: true, Name: "Create" } method ||
                        !SymbolEqualityComparer.Default.Equals(method.ContainingType, factory))
                        return;

                    checkedFactory = true;
                }

                AnalyzePatterns(lambda, ctx, akkaContext);
            }
        }, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzePatterns(SyntaxNode root, SyntaxNodeAnalysisContext ctx, AkkaContext akkaContext)
    {
        var sharding = akkaContext.AkkaClusterSharding;
        foreach (var node in root.DescendantNodes())
        {
            var type = node switch
            {
                DeclarationPatternSyntax pattern => pattern.Type,
                BinaryExpressionSyntax { Right: TypeSyntax target } binary when binary.IsKind(SyntaxKind.AsExpression) => target,
                _ => null
            };

            if (type is null)
                continue;

            var symbol = ctx.SemanticModel.GetTypeInfo(type, ctx.CancellationToken).Type;
            if (SymbolEqualityComparer.Default.Equals(symbol, sharding.StartEntityType) ||
                SymbolEqualityComparer.Default.Equals(symbol, sharding.ShardEnvelopeType))
            {
                ctx.ReportDiagnostic(Diagnostic.Create(
                    RuleDescriptors.Ak2001DoNotUseAutomaticallyHandledMessagesInShardMessageExtractor,
                    node.GetLocation()));
            }
        }
    }
}