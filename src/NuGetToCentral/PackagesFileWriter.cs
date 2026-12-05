// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;

namespace NuGetToCentral;

/// <summary>Writes package versions into a <c>Directory.Packages.props</c> file, keeping what it already holds.</summary>
internal static class PackagesFileWriter
{
    /// <summary>The item type of a central package version.</summary>
    private const string PackageVersionItem = "PackageVersion";

    /// <summary>The metadata that holds a package version.</summary>
    private const string VersionMetadata = "Version";

    /// <summary>Writes the versions to the file, creating it when it does not exist.</summary>
    /// <param name="path">The <c>Directory.Packages.props</c> path.</param>
    /// <param name="packages">The packages for each condition; the empty condition holds the unconditional versions.</param>
    /// <param name="collection">The project collection that owns loaded files.</param>
    internal static void Write(string path, Dictionary<string, Dictionary<string, PackageProjectDetails>> packages, ProjectCollection collection)
    {
        var root = File.Exists(path)
            ? ProjectRootElement.Open(path, collection, preserveFormatting: true)
            : ProjectRootElement.Create(path, collection, NewProjectFileOptions.None);

        // AddProperty updates an existing unconditional property rather than adding a second one.
        _ = root.AddProperty("ManagePackageVersionsCentrally", "true");
        _ = root.AddProperty("CentralPackageTransitivePinningEnabled", "true");

        _ = packages.TryGetValue(string.Empty, out var unconditional);
        var groupVersions = new Dictionary<(string Condition, string Property), PackageVersion>();
        var conditions = new List<string>(packages.Keys);
        conditions.Sort(StringComparer.Ordinal);

        foreach (var condition in conditions)
        {
            WriteCondition(root, condition, packages[condition], unconditional, groupVersions);
        }

        foreach (var ((condition, property), version) in groupVersions)
        {
            SetProperty(root, condition, property, version.Version.ToNormalizedString());
        }

        root.Save();
    }

    /// <summary>Writes the entries for one condition and records the highest version of each version group.</summary>
    /// <param name="root">The packages file.</param>
    /// <param name="condition">The condition, or an empty string for unconditional entries.</param>
    /// <param name="packages">The packages under the condition.</param>
    /// <param name="unconditional">The unconditional packages, or <see langword="null"/> when there are none.</param>
    /// <param name="groupVersions">The highest version seen for each condition and version property.</param>
    private static void WriteCondition(
        ProjectRootElement root,
        string condition,
        Dictionary<string, PackageProjectDetails> packages,
        Dictionary<string, PackageProjectDetails>? unconditional,
        Dictionary<(string Condition, string Property), PackageVersion> groupVersions)
    {
        var names = new List<string>(packages.Keys);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            var (packageVersion, group) = packages[name];

            // A conditional entry that matches the unconditional one would declare the package twice for nothing.
            if (condition.Length > 0 && unconditional is not null && unconditional.TryGetValue(name, out var shared) && shared.PackageVersion.Version == packageVersion.Version)
            {
                continue;
            }

            var versionText = group is null ? packageVersion.Version.ToNormalizedString() : $"$({group.VersionPropertyName})";
            SetPackageVersion(root, condition, name, versionText);

            if (group is not { AlreadyDeclared: false })
            {
                continue;
            }

            var key = (condition, group.VersionPropertyName);
            if (!groupVersions.TryGetValue(key, out var current) || packageVersion.Version > current.Version)
            {
                groupVersions[key] = packageVersion;
            }
        }
    }

    /// <summary>Updates the package's existing entry under the condition, or adds one.</summary>
    /// <param name="root">The packages file.</param>
    /// <param name="condition">The item group condition.</param>
    /// <param name="packageId">The package ID.</param>
    /// <param name="version">The version or version property reference.</param>
    private static void SetPackageVersion(ProjectRootElement root, string condition, string packageId, string version)
    {
        ProjectItemGroupElement? target = null;
        foreach (var itemGroup in root.ItemGroups)
        {
            if (!string.Equals(itemGroup.Condition.Trim(), condition, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var item in itemGroup.Items)
            {
                if (!string.Equals(item.ItemType, PackageVersionItem, StringComparison.OrdinalIgnoreCase) || !string.Equals(item.Include, packageId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                SetMetadata(item, version);
                return;
            }

            target ??= itemGroup;
        }

        if (target is null)
        {
            target = root.AddItemGroup();
            target.Condition = condition;
        }

        var added = target.AddItem(PackageVersionItem, packageId);
        _ = added.AddMetadata(VersionMetadata, version, expressAsAttribute: true);
    }

    /// <summary>Sets the version metadata on an existing entry.</summary>
    /// <param name="item">The package version item.</param>
    /// <param name="version">The version.</param>
    private static void SetMetadata(ProjectItemElement item, string version)
    {
        foreach (var metadata in item.Metadata)
        {
            if (!string.Equals(metadata.Name, VersionMetadata, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            metadata.Value = version;
            return;
        }

        _ = item.AddMetadata(VersionMetadata, version, expressAsAttribute: true);
    }

    /// <summary>Sets a property under a condition, adding a property group for the condition when needed.</summary>
    /// <param name="root">The packages file.</param>
    /// <param name="condition">The property group condition.</param>
    /// <param name="name">The property name.</param>
    /// <param name="value">The property value.</param>
    private static void SetProperty(ProjectRootElement root, string condition, string name, string value)
    {
        if (condition.Length == 0)
        {
            _ = root.AddProperty(name, value);
            return;
        }

        ProjectPropertyGroupElement? target = null;
        foreach (var propertyGroup in root.PropertyGroups)
        {
            if (!string.Equals(propertyGroup.Condition.Trim(), condition, StringComparison.Ordinal))
            {
                continue;
            }

            target ??= propertyGroup;
            foreach (var property in propertyGroup.Properties)
            {
                if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                property.Value = value;
                return;
            }
        }

        if (target is null)
        {
            target = root.AddPropertyGroup();
            target.Condition = condition;
        }

        _ = target.AddProperty(name, value);
    }
}
