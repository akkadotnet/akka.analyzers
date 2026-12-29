// -----------------------------------------------------------------------
//  <copyright file="ShouldUseImmutableEnumerableForStreamAggregateAnalyzer.cs" company="Akka.NET Project">
//      Copyright (C) 2013-2025 .NET Foundation <https://github.com/akkadotnet/akka.net>
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using Akka.Analyzers.Context;
using Akka.Analyzers.Context.Streams;
using Akka.Analyzers.Context.System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Akka.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class ShouldUseImmutableEnumerableForStreamAggregateAnalyzer()
    : AkkaDiagnosticAnalyzer(RuleDescriptors.Ak2007MustUseImmutableEnumerableForStreamAggregate)
{
    private static readonly Version RelevantVersion = new(1, 5, 0, 0);
    
    protected override bool ShouldAnalyze(AkkaContext akkaContext)
    {
        Guard.AssertIsNotNull(akkaContext);
        
        // Akka.Streams has to be installed and the version of it used has to be greater than or equal to v1.5.0
        return akkaContext.HasAkkaStreamsInstalled && akkaContext.AkkaStreams.Version >= RelevantVersion;
    }

    public override void AnalyzeCompilation(CompilationStartAnalysisContext context, AkkaContext akkaContext)
    {
        Guard.AssertIsNotNull(context);
        Guard.AssertIsNotNull(akkaContext);

        // Share symbols across concurrent callbacks for this compilation, resolving only what we use.
        var aggregateMethods = new Lazy<ImmutableArray<IMethodSymbol>>(akkaContext.AkkaStreams.GetAllAggregateMethods);
        var immutableTypes = new Lazy<ImmutableArray<INamedTypeSymbol>>(akkaContext.SystemCollectionsImmutable.GetAllImmutableCollectionTypes);
        context.RegisterSyntaxNodeAction(AnalyzeInvocationExpression, SyntaxKind.InvocationExpression);

        void AnalyzeInvocationExpression(SyntaxNodeAnalysisContext ctx)
        {
            var invocationExpr = (InvocationExpressionSyntax)ctx.Node;
            if (invocationExpr.GetInvocationName() is not (null or "Aggregate" or "AggregateAsync" or "RunAggregate" or "RunAggregateAsync"))
                return;

            if (ctx.SemanticModel.GetSymbolInfo(invocationExpr, ctx.CancellationToken).Symbol is not IMethodSymbol methodSymbol ||
                !IsAggregateMethod(methodSymbol, aggregateMethods.Value))
                return;

            var zeroParameterType = GetZeroParameterType(methodSymbol);
            if (zeroParameterType == null || !IsEnumerable(zeroParameterType, akkaContext) ||
                IsImmutableEnumerable(zeroParameterType, immutableTypes))
                return;

            ctx.ReportDiagnostic(Diagnostic.Create(
                RuleDescriptors.Ak2007MustUseImmutableEnumerableForStreamAggregate,
                invocationExpr.GetLocation()));
        }
    }

    private static ITypeSymbol? GetZeroParameterType(IMethodSymbol methodSymbol)
    {
        // Get the original definition to work with the unconstructed method
        var originalMethod = methodSymbol.ConstructedFrom;
        while (!ReferenceEquals(originalMethod, originalMethod.ConstructedFrom))
            originalMethod = originalMethod.ConstructedFrom;

        // For static methods, we need to check ReducedFrom to get the original method
        if (originalMethod is { IsStatic: true, ReducedFrom: not null })
        {
            originalMethod = originalMethod.ReducedFrom;
        }

        // Find the parameter that represents the zero value
        // For aggregate methods, this is typically the first parameter after any source/flow parameters
        for (int i = 0; i < originalMethod.Parameters.Length; i++)
        {
            var parameter = originalMethod.Parameters[i];
            
            // Look for parameters with names like "zero", "seed", "initial", etc.
            if (parameter.Name.Equals("zero", StringComparison.OrdinalIgnoreCase) ||
                parameter.Name.Equals("seed", StringComparison.OrdinalIgnoreCase) ||
                parameter.Name.Equals("initial", StringComparison.OrdinalIgnoreCase) ||
                parameter.Name.Equals("initialValue", StringComparison.OrdinalIgnoreCase))
            {
                // Map the original parameter type to the constructed type
                var originalParameterType = parameter.Type;
                var constructedParameterType = methodSymbol.Parameters[i].Type;
                
                // If the original type is a type parameter, find the corresponding type argument
                if (originalParameterType is ITypeParameterSymbol typeParam)
                {
                    var typeParamIndex = originalMethod.TypeParameters.IndexOf(typeParam);
                    if (typeParamIndex >= 0 && typeParamIndex < methodSymbol.TypeArguments.Length)
                    {
                        return methodSymbol.TypeArguments[typeParamIndex];
                    }
                }
                
                // If it's not a type parameter, return the constructed type
                return constructedParameterType;
            }
        }

        // Fallback: if we can't find a named parameter, assume that:
        // * the second type parameter is the init type if it is a static method.
        // * the first type parameter is the init type if it is NOT a static method.
        // This is a reasonable assumption for most aggregate methods
        if(methodSymbol is { IsStatic: true, TypeArguments.Length: > 1 })
            return methodSymbol.TypeArguments[1];
        
        if (methodSymbol.TypeArguments.Length > 0)
            return methodSymbol.TypeArguments[0];

        return null;
    }

    private static bool IsAggregateMethod(IMethodSymbol methodSymbol, ImmutableArray<IMethodSymbol> aggregateMethods)
    {
        var originalMethod = methodSymbol;
        // For static methods, we need to check ReducedFrom to get the original method
        while (originalMethod.ReducedFrom is not null)
            originalMethod = originalMethod.ReducedFrom;

        // Get the original definition to compare against
        while (!ReferenceEquals(originalMethod, originalMethod.ConstructedFrom))
            originalMethod = originalMethod.ConstructedFrom;

        // Convert to the generic method definition
        var genericMethod = originalMethod.OriginalDefinition;

        // Check if this method is any of the aggregate methods from our contexts (compare generic definitions)
        foreach (var method in aggregateMethods)
        {
            if (SymbolEqualityComparer.Default.Equals(genericMethod, method.OriginalDefinition))
                return true;
        }

        return false;
    }

    // Update IsEnumerable to use the extension methods
    private static bool IsEnumerable(ITypeSymbol typeSymbol, AkkaContext akkaContext)
    {
        var iEnumerableType = akkaContext.SystemCollections.IEnumerableType;
        var iEnumerableGenericType = akkaContext.SystemCollections.IEnumerableGenericType;
        if (iEnumerableType == null || iEnumerableGenericType == null)
            return false;
        return typeSymbol.IsDerivedOrImplements(iEnumerableType) ||
               typeSymbol.IsDerivedOrImplements(iEnumerableGenericType);
    }

    private static bool IsImmutableEnumerable(ITypeSymbol typeSymbol, Lazy<ImmutableArray<INamedTypeSymbol>> immutableTypes)
    {
        // Allow string as an immutable enumerable
        if (typeSymbol.SpecialType == SpecialType.System_String)
            return true;

        // Allow Akka.IO.ByteString, which is immutable but implements IEnumerable<byte>
        if (typeSymbol is
            {
                Name: "ByteString",
                ContainingNamespace:
                {
                    Name: "IO",
                    ContainingNamespace.Name: "Akka",
                    ContainingNamespace.ContainingNamespace.IsGlobalNamespace: true
                }
            })
            return true;

        // Allow IImmutable* interfaces from System.Collections.Immutable
        if (typeSymbol is INamedTypeSymbol namedType &&
            namedType.Name.StartsWith("IImmutable", StringComparison.Ordinal) &&
            namedType.ContainingNamespace is
            {
                Name: "Immutable",
                ContainingNamespace.Name: "Collections",
                ContainingNamespace.ContainingNamespace.Name: "System",
                ContainingNamespace.ContainingNamespace.ContainingNamespace.IsGlobalNamespace: true
            })
            return true;

        return typeSymbol.OriginalDefinition is INamedTypeSymbol definition &&
               immutableTypes.Value.Contains(definition, SymbolEqualityComparer.Default);
    }
} 