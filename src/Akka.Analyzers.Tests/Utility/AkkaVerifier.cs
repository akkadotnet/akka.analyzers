// -----------------------------------------------------------------------
//  <copyright file="AkkaVerifier.cs" company="Akka.NET Project">
//      Copyright (C) 2013-2024 .NET Foundation <https://github.com/akkadotnet/akka.net>
// </copyright>
// -----------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;

namespace Akka.Analyzers.Tests.Utility;

/**
 * Code inspired by https://github.com/xunit/xunit.analyzers/blob/main/src/xunit.analyzers.tests/Utility/CSharpVerifier.cs
 */

[SuppressMessage("Design", "CA1000:Do not declare static members on generic types")]
public sealed class AkkaVerifier<TAnalyzer> where TAnalyzer : DiagnosticAnalyzer, new()
{
    /// <summary>
    ///     Creates a diagnostic result for the diagnostic referenced in <see cref="TAnalyzer" />.
    /// </summary>
    public static DiagnosticResult Diagnostic()
    {
        return CSharpCodeFixVerifier<TAnalyzer, EmptyCodeFixProvider, DefaultVerifier>.Diagnostic();
    }

    /// <summary>
    ///     Creates a diagnostic result for the diagnostic referenced in <see cref="TAnalyzer" />.
    /// </summary>
    public static DiagnosticResult Diagnostic(string id)
    {
        return CSharpCodeFixVerifier<TAnalyzer, EmptyCodeFixProvider, DefaultVerifier>.Diagnostic(id);
    }

    public static Task VerifyAnalyzer(string source, params DiagnosticResult[] diagnostics)
    {
        return VerifyAnalyzer(new[] { source }, diagnostics);
    }

    /// <summary>
    ///     Verifies against a single version of Akka.NET, for samples that can't compile against the others.
    /// </summary>
    public static Task VerifyAnalyzer(AkkaTestVersion version, string source, params DiagnosticResult[] diagnostics)
    {
        return RunAsync(references =>
        {
            var test = new AkkaTest(references) { TestCode = source };
            test.ExpectedDiagnostics.AddRange(diagnostics);
            return test;
        }, version);
    }

    public static Task VerifyAnalyzer(string[] sources, params DiagnosticResult[] diagnostics)
    {
        Guard.AssertIsNotNull(sources);

        return RunAsync(references =>
        {
            var test = new AkkaTest(references);
            foreach (var source in sources)
                test.TestState.Sources.Add(source);

            test.ExpectedDiagnostics.AddRange(diagnostics);
            return test;
        });
    }

    public static Task VerifyCodeFix(string before, string after, string fixerActionKey,
        params DiagnosticResult[] diagnostics)
    {
        Guard.AssertIsNotNull(before);
        Guard.AssertIsNotNull(after);

        return RunAsync(references =>
        {
            var test = new AkkaTest(references)
            {
                TestCode = before,
                FixedCode = after,
                CodeActionEquivalenceKey = fixerActionKey
            };
            test.TestState.ExpectedDiagnostics.AddRange(diagnostics);
            return test;
        });
    }

    public static Task VerifyCodeFix(
        string before,
        string after,
        string fixerActionKey,
        DiagnosticResult[] diagnostics,
        DiagnosticResult[] fixedDiagnostics)
    {
        Guard.AssertIsNotNull(before);
        Guard.AssertIsNotNull(after);

        return RunAsync(references =>
        {
            var test = new AkkaTest(references)
            {
                TestCode = before,
                FixedCode = after,
                CodeActionEquivalenceKey = fixerActionKey, 
            };
            test.TestState.ExpectedDiagnostics.AddRange(diagnostics);
            test.FixedState.ExpectedDiagnostics.AddRange(fixedDiagnostics);
            return test;
        });
    }
    
    public static Task VerifyCodeFix(
        string before,
        string after,
        string fixerActionKey,
        int incrementalIterations,
        CodeFixTestBehaviors codeFixBehaviors,
        DiagnosticResult[] diagnostics,
        DiagnosticResult[] fixedDiagnostics)
    {
        Guard.AssertIsNotNull(before);
        Guard.AssertIsNotNull(after);

        return RunAsync(references =>
        {
            var test = new AkkaTest(references)
            {
                TestCode = before,
                FixedCode = after,
                CodeActionEquivalenceKey = fixerActionKey, 
                NumberOfIncrementalIterations = incrementalIterations,
                CodeFixTestBehaviors = codeFixBehaviors
            };
            test.TestState.ExpectedDiagnostics.AddRange(diagnostics);
            test.FixedState.ExpectedDiagnostics.AddRange(fixedDiagnostics);
            return test;
        });
    }

    private static Task RunAsync(Func<ReferenceAssemblies, AkkaTest> createTest, params AkkaTestVersion[] versions)
    {
        return ReferenceAssembliesHelper.ForEachVersionAsync(
            version => createTest(version.References).RunAsync(), versions);
    }

    private sealed class AkkaTest(ReferenceAssemblies references) : TestBase(references);

    private class TestBase : CSharpCodeFixTest<TAnalyzer, EmptyCodeFixProvider, DefaultVerifier>
    {
        protected TestBase(ReferenceAssemblies referenceAssemblies)
        {
            ReferenceAssemblies = referenceAssemblies;

            // Diagnostics are reported in both normal and generated code
            TestBehaviors |= TestBehaviors.SkipGeneratedCodeCheck;

            // Tests that check for messages should run independent of current system culture.
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        }

        protected override IEnumerable<CodeFixProvider> GetCodeFixProviders()
        {
            var analyzer = new TAnalyzer();

            foreach (var provider in CodeFixProviderDiscovery.GetCodeFixProviders(Language))
                if (analyzer.SupportedDiagnostics.Any(diagnostic =>
                        provider.FixableDiagnosticIds.Contains(diagnostic.Id)))
                    yield return provider;
        }
    }
}