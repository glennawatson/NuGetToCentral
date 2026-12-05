// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace NuGetToCentral;

/// <summary>A resolved package and the version group it belongs to.</summary>
/// <param name="PackageVersion">The package and its version.</param>
/// <param name="GroupInfo">The version group, or <see langword="null"/> when the package has its own version.</param>
internal sealed record PackageProjectDetails(PackageVersion PackageVersion, GroupInfo? GroupInfo);
