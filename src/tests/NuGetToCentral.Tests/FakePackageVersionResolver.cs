// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using NuGet.Versioning;

namespace NuGetToCentral.Tests;

/// <summary>Resolves version ranges against a fixed list of published versions, without a network.</summary>
internal sealed class FakePackageVersionResolver : IPackageVersionResolver
{
    /// <summary>The published versions by package ID.</summary>
    private readonly Dictionary<string, List<NuGetVersion>> _published = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Gets the package IDs the converter asked about.</summary>
    internal List<string> Requests { get; } = [];

    /// <inheritdoc/>
    public Task<NuGetVersion?> ResolveAsync(string packageId, VersionRange range, CancellationToken cancellationToken)
    {
        Requests.Add(packageId);
        var versions = _published.TryGetValue(packageId, out var found) ? found : [];
        return Task.FromResult(range.FindBestMatch(versions));
    }

    /// <summary>Adds published versions of a package.</summary>
    /// <param name="packageId">The package ID.</param>
    /// <param name="versions">The versions.</param>
    /// <returns>This resolver.</returns>
    internal FakePackageVersionResolver Publish(string packageId, params string[] versions)
    {
        var list = new List<NuGetVersion>(versions.Length);
        foreach (var version in versions)
        {
            list.Add(NuGetVersion.Parse(version));
        }

        _published[packageId] = list;
        return this;
    }
}
