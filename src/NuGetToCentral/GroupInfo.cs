// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace NuGetToCentral;

/// <summary>Packages that share one version property in the generated file.</summary>
/// <param name="GroupName">The package ID, or the ID prefix when <paramref name="IsPrefix"/> is set.</param>
/// <param name="VersionPropertyName">The MSBuild property that holds the shared version.</param>
/// <param name="AlreadyDeclared">Whether the property is declared elsewhere, so the generated file must not write it.</param>
/// <param name="IsPrefix">Whether <paramref name="GroupName"/> matches every package ID that starts with it.</param>
internal sealed record GroupInfo(string GroupName, string VersionPropertyName, bool AlreadyDeclared, bool IsPrefix)
{
    /// <summary>Checks whether a package belongs to this group.</summary>
    /// <param name="packageId">The package ID.</param>
    /// <returns><see langword="true"/> when the package belongs to the group.</returns>
    internal bool Matches(string packageId) =>
        IsPrefix
            ? packageId.StartsWith(GroupName, StringComparison.OrdinalIgnoreCase)
            : string.Equals(packageId, GroupName, StringComparison.OrdinalIgnoreCase);
}
