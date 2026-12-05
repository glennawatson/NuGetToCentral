// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using NuGet.Versioning;

namespace NuGetToCentral;

/// <summary>A package ID and a resolved version.</summary>
/// <param name="Name">The package ID.</param>
/// <param name="Version">The resolved version.</param>
internal readonly record struct PackageVersion(string Name, NuGetVersion Version);
