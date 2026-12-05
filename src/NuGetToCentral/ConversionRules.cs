// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace NuGetToCentral;

/// <summary>Rules that shape the generated <c>Directory.Packages.props</c>.</summary>
internal sealed class ConversionRules
{
    /// <summary>The version property shared by the Fody packages.</summary>
    private const string FodyVersion = "FodyVersion";

    /// <summary>Gets the rules used by the command line tool, tuned for the ReactiveUI repositories.</summary>
    public static ConversionRules ReactiveUI { get; } = new()
    {
        Groups =
        [
            new("Microsoft.Maui", "MauiVersion", true, true),
            new("xunit", "XUnitVersion", false, false),
            new("xunit.runner.console", "XUnitVersion", false, false),
            new("Xamarin.Android.Support", "XamarinAndroidSupportVersion", false, true),
            new("splat", "SplatVersion", false, true),
            new("avalonia", "AvaloniaVersion", false, true),
            new("reactiveui", "ReactiveUIVersion", false, true),
            new("fody", FodyVersion, false, false),
            new("FodyHelpers", FodyVersion, false, false),
            new("FodyPackaging", FodyVersion, false, false),
        ],
        IgnoredGroupConditions =
        [
            with(StringComparer.OrdinalIgnoreCase),
            "$(IsTestProject)",
            "'$(IsTestProject)' != 'true'",
            "$(IsTestProject) or $(MSBuildProjectName.Contains('TestRunner'))",
        ],
        PackageConditionOverrides = CreateOverrides(("Microsoft.WindowsAppSDK", "'$(UseMaui)' != 'true'")),
    };

    /// <summary>Gets the groups of packages that share a version property.</summary>
    public IReadOnlyList<GroupInfo> Groups { get; init; } = [];

    /// <summary>Gets item group conditions that are treated as unconditional, because they only pick project types.</summary>
    public HashSet<string> IgnoredGroupConditions { get; init; } = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Gets conditions to put unconditional references of particular packages under.</summary>
    public Dictionary<string, string> PackageConditionOverrides { get; init; } = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Finds the version group for a package.</summary>
    /// <param name="packageId">The package ID.</param>
    /// <returns>The first matching group, or <see langword="null"/> when none matches.</returns>
    internal GroupInfo? FindGroup(string packageId)
    {
        foreach (var group in Groups)
        {
            if (group.Matches(packageId))
            {
                return group;
            }
        }

        return null;
    }

    /// <summary>Builds a case-insensitive map of package IDs to conditions.</summary>
    /// <param name="entries">The package IDs and their conditions.</param>
    /// <returns>The map.</returns>
    private static Dictionary<string, string> CreateOverrides(params ReadOnlySpan<(string PackageId, string Condition)> entries)
    {
        Dictionary<string, string> overrides = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (var (packageId, condition) in entries)
        {
            overrides[packageId] = condition;
        }

        return overrides;
    }
}
