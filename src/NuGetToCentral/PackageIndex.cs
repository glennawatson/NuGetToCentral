// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization;

namespace NuGetToCentral;

/// <summary>The package version list returned by the NuGet package base address resource.</summary>
/// <param name="Versions">The published versions, including prereleases and unlisted versions.</param>
internal sealed record PackageIndex([property: JsonPropertyName("versions")] IReadOnlyList<string>? Versions);
