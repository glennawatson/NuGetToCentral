// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using Microsoft.Build.Construction;
using NuGet.Versioning;

namespace NuGetToCentral;

/// <summary>Reads the versioned package references in an MSBuild file and removes their versions.</summary>
/// <param name="resolver">Resolves floating and other open version ranges.</param>
/// <param name="rules">The conversion rules.</param>
/// <param name="log">Receives warnings about references that are left alone.</param>
internal sealed partial class ProjectPackageScanner(IPackageVersionResolver resolver, ConversionRules rules, TextWriter log)
{
    /// <summary>The item type of a package reference.</summary>
    private const string PackageReferenceItem = "PackageReference";

    /// <summary>The metadata that holds a package version.</summary>
    private const string VersionMetadata = "Version";

    /// <summary>Resolves floating and other open version ranges.</summary>
    private readonly IPackageVersionResolver _resolver = resolver;

    /// <summary>The conversion rules.</summary>
    private readonly ConversionRules _rules = rules;

    /// <summary>Receives warnings about references that are left alone.</summary>
    private readonly TextWriter _log = log;

    /// <summary>Reads each versioned package reference, resolves its version and removes the version from the file.</summary>
    /// <param name="project">The MSBuild file, changed in memory.</param>
    /// <param name="cancellationToken">Cancels version lookups.</param>
    /// <returns>Each package with the condition its central version goes under.</returns>
    internal async Task<List<(string Condition, PackageProjectDetails Package)>> ScanAsync(ProjectRootElement project, CancellationToken cancellationToken)
    {
        var found = new List<(string Condition, PackageProjectDetails Package)>();
        foreach (var (itemGroup, condition) in EnumerateItemGroups(project))
        {
            var groupCondition = NormalizeCondition(condition);
            foreach (var item in itemGroup.Items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.Equals(item.ItemType, PackageReferenceItem, StringComparison.OrdinalIgnoreCase) || item.Include.Length == 0)
                {
                    continue;
                }

                var details = await ScanReferenceAsync(project, item, cancellationToken).ConfigureAwait(false);
                if (details is null)
                {
                    continue;
                }

                var packageCondition = groupCondition.Length == 0 && _rules.PackageConditionOverrides.TryGetValue(item.Include, out var overrideCondition)
                    ? overrideCondition
                    : groupCondition;
                found.Add((packageCondition, details));
            }
        }

        return found;
    }

    /// <summary>Lists the item groups at the top of the file and inside <c>Choose</c> blocks, with the condition that applies to each.</summary>
    /// <param name="project">The MSBuild file.</param>
    /// <returns>The item groups and their conditions.</returns>
    private static List<(ProjectItemGroupElement Group, string Condition)> EnumerateItemGroups(ProjectRootElement project)
    {
        var groups = new List<(ProjectItemGroupElement Group, string Condition)>();
        foreach (var itemGroup in project.ItemGroups)
        {
            // ItemGroups also returns the groups nested in Choose blocks; those are added below with their When condition.
            if (itemGroup.Parent is ProjectRootElement)
            {
                groups.Add((itemGroup, itemGroup.Condition));
            }
        }

        foreach (var choose in project.ChooseElements)
        {
            foreach (var when in choose.WhenElements)
            {
                foreach (var itemGroup in when.ItemGroups)
                {
                    groups.Add((itemGroup, when.Condition));
                }
            }
        }

        return groups;
    }

    /// <summary>Matches a version given as a single property, such as <c>$(SplatVersion)</c>.</summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"^\$\(([^)]+)\)$", RegexOptions.CultureInvariant)]
    private static partial Regex PropertyReferenceRegex();

    /// <summary>Looks up the value of a property declared in the same file.</summary>
    /// <param name="project">The MSBuild file.</param>
    /// <param name="propertyName">The property name.</param>
    /// <returns>The last declared value, or <see langword="null"/> when the file does not declare it.</returns>
    private static string? FindPropertyValue(ProjectRootElement project, string propertyName)
    {
        string? value = null;
        foreach (var property in project.Properties)
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
            }
        }

        return value;
    }

    /// <summary>Trims a condition and treats the conditions in the rules' ignore list as no condition.</summary>
    /// <param name="condition">The condition.</param>
    /// <returns>The normalised condition, or an empty string.</returns>
    private string NormalizeCondition(string? condition)
    {
        var trimmed = condition?.Trim() ?? string.Empty;
        return trimmed.Length == 0 || _rules.IgnoredGroupConditions.Contains(trimmed) ? string.Empty : trimmed;
    }

    /// <summary>Resolves one package reference and removes its version metadata.</summary>
    /// <param name="project">The MSBuild file.</param>
    /// <param name="item">The package reference.</param>
    /// <param name="cancellationToken">Cancels the version lookup.</param>
    /// <returns>The package, or <see langword="null"/> when the reference is left as it is.</returns>
    private async Task<PackageProjectDetails?> ScanReferenceAsync(ProjectRootElement project, ProjectItemElement item, CancellationToken cancellationToken)
    {
        ProjectMetadataElement? versionElement = null;
        foreach (var metadata in item.Metadata)
        {
            if (string.Equals(metadata.Name, VersionMetadata, StringComparison.OrdinalIgnoreCase))
            {
                versionElement = metadata;
            }
        }

        // A reference without a version is already managed centrally, or is an Update item that only sets metadata.
        if (versionElement is null)
        {
            return null;
        }

        var versionText = versionElement.Value.Trim();
        var match = PropertyReferenceRegex().Match(versionText);
        if (match.Success)
        {
            versionText = FindPropertyValue(project, match.Groups[1].Value) ?? versionText;
        }

        if (!VersionRange.TryParse(versionText, out var range))
        {
            var message = $"warning: {project.FullPath}: cannot read version '{versionElement.Value}' of {item.Include}; left unchanged.";
            await _log.WriteLineAsync(message.AsMemory(), cancellationToken).ConfigureAwait(false);
            return null;
        }

        var version = await ResolveAsync(item.Include, range, cancellationToken).ConfigureAwait(false);
        if (version is null)
        {
            var message = $"warning: {project.FullPath}: no published version of {item.Include} matches '{versionText}'; left unchanged.";
            await _log.WriteLineAsync(message.AsMemory(), cancellationToken).ConfigureAwait(false);
            return null;
        }

        item.RemoveChild(versionElement);
        return new(new(item.Include, version), _rules.FindGroup(item.Include));
    }

    /// <summary>Picks the version a range selects, asking the package source only when the range is open.</summary>
    /// <param name="packageId">The package ID.</param>
    /// <param name="range">The version range.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The version, or <see langword="null"/> when none matches.</returns>
    private Task<NuGetVersion?> ResolveAsync(string packageId, VersionRange range, CancellationToken cancellationToken) =>
        // A plain version such as 1.2.3 means "1.2.3 or higher" and restore picks 1.2.3, so no lookup is needed.
        range is { IsFloating: false, HasLowerBound: true, IsMinInclusive: true, MinVersion: { } minVersion }
            ? Task.FromResult<NuGetVersion?>(minVersion)
            : _resolver.ResolveAsync(packageId, range, cancellationToken);
}
