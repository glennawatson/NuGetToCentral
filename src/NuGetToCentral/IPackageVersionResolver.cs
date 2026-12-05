// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using NuGet.Versioning;

namespace NuGetToCentral;

/// <summary>Turns a version range, such as a floating version, into one concrete version.</summary>
internal interface IPackageVersionResolver
{
    /// <summary>Finds the version a range selects.</summary>
    /// <param name="packageId">The package ID.</param>
    /// <param name="range">The version range from the project.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The selected version, or <see langword="null"/> when no published version satisfies the range.</returns>
    Task<NuGetVersion?> ResolveAsync(string packageId, VersionRange range, CancellationToken cancellationToken);
}
