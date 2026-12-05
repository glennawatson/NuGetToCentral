// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Build.Locator;

namespace NuGetToCentral.Tests;

/// <summary>Locates the installed MSBuild once, before any test loads MSBuild types.</summary>
internal static class MSBuildRegistration
{
    /// <summary>Registers the MSBuild that ships with the installed .NET SDK.</summary>
    [Before(TestSession)]
    public static void RegisterMSBuild()
    {
        if (!MSBuildLocator.IsRegistered)
        {
            _ = MSBuildLocator.RegisterDefaults();
        }
    }
}
