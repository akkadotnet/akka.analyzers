// -----------------------------------------------------------------------
//  <copyright file="ReferenceAssembliesHelper.cs" company="Akka.NET Project">
//      Copyright (C) 2013-2024 .NET Foundation <https://github.com/akkadotnet/akka.net>
// </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using Microsoft.CodeAnalysis.Testing;

namespace Akka.Analyzers.Tests.Utility;

/// <summary>
///     A version of Akka.NET that the test samples are compiled against.
/// </summary>
public sealed class AkkaTestVersion
{
    internal AkkaTestVersion(string version, ReferenceAssemblies framework)
    {
        Version = version;

        // TODO: does this bring all other transitive dependencies?
        References = framework.AddPackages(
            ImmutableArray<PackageIdentity>.Empty
                .Add(new PackageIdentity("Akka.Cluster.Sharding", version))
                .Add(new PackageIdentity("Akka.Streams", version))
        );
    }

    public string Version { get; }

    public ReferenceAssemblies References { get; }

    public override string ToString() => $"Akka.NET {Version}";
}

/// <summary>
///     Used to help us load the correct reference assemblies for the versions of Akka.NET being tested.
/// </summary>
/// <remarks>
///     When changing any of these versions, make sure to update the 'PackageDownload' elements
///     inside of the 'Directory.Build.props' file.
/// </remarks>
public static class ReferenceAssembliesHelper
{
    // Can't use ReferenceAssemblies.Net.Net80 because it's too new for Microsoft.CodeAnalysis 4.2.0
    public static AkkaTestVersion Akka15 { get; } = new("1.5.15", Net("net8.0", "8.0.0"));

    // Akka.NET 1.6 only targets net10.0
    public static AkkaTestVersion Akka16 { get; } = new("1.6.0-rc.1", Net("net10.0", "10.0.0"));

    /// <summary>
    ///     Every version that a test runs against unless it asks for a specific one.
    /// </summary>
    public static IReadOnlyList<AkkaTestVersion> All { get; } = new[] { Akka15, Akka16 };

    /// <summary>
    ///     Runs <paramref name="test" /> against each version, naming the version in any failure.
    /// </summary>
    public static async Task ForEachVersionAsync(Func<AkkaTestVersion, Task> test, params AkkaTestVersion[] versions)
    {
        Guard.AssertIsNotNull(test);
        Guard.AssertIsNotNull(versions);

        foreach (var version in versions.Length == 0 ? All : versions)
        {
            try
            {
                await test(version);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Failed against {version}: {ex.Message}", ex);
            }
        }
    }

    private static ReferenceAssemblies Net(string framework, string version)
    {
        return new ReferenceAssemblies(
            framework,
            new PackageIdentity("Microsoft.NETCore.App.Ref", version),
            Path.Combine("ref", framework)
        );
    }
}
