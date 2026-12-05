// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace NuGetToCentral.Tests;

/// <summary>Tests for <see cref="CentralPackageConverter"/> against real MSBuild files.</summary>
public class CentralPackageConverterTests
{
    /// <summary>The solution file name.</summary>
    private const string SolutionFile = "App.slnx";

    /// <summary>The first project path.</summary>
    private const string AppProject = "App/App.csproj";

    /// <summary>The second project path.</summary>
    private const string LibProject = "Lib/Lib.csproj";

    /// <summary>The generated packages file.</summary>
    private const string PackagesFile = "Directory.Packages.props";

    /// <summary>The build props file name.</summary>
    private const string BuildPropsFile = "Directory.Build.props";

    /// <summary>The subfolder used by the folder boundary test.</summary>
    private const string SourceFolder = "src";

    /// <summary>The build output folder used by the skip test.</summary>
    private const string BinFolder = "bin";

    /// <summary>The MSBuild item that holds a central version.</summary>
    private const string PackageVersionItem = "PackageVersion";

    /// <summary>The MSBuild item that references a package.</summary>
    private const string PackageReferenceItem = "PackageReference";

    /// <summary>The MSBuild metadata that holds a version.</summary>
    private const string VersionMetadata = "Version";

    /// <summary>A package that the tests reference.</summary>
    private const string Json = "Newtonsoft.Json";

    /// <summary>Another package that the tests reference.</summary>
    private const string Polly = "Polly";

    /// <summary>A version of <see cref="Json"/>.</summary>
    private const string JsonVersion = "13.0.3";

    /// <summary>A version of <see cref="Polly"/>.</summary>
    private const string PollyVersion = "8.4.0";

    /// <summary>The condition used by the conditional tests.</summary>
    private const string WindowsCondition = "'$(OS)' == 'Windows_NT'";

    /// <summary>An item group referencing <see cref="Json"/> at <see cref="JsonVersion"/>.</summary>
    private const string JsonReference = $"""<ItemGroup><PackageReference Include="{Json}" Version="{JsonVersion}" /></ItemGroup>""";

    /// <summary>Verifies that versions move out of the project and into the central file.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_VersionedReferences_MovesVersionsToPackagesFile(CancellationToken cancellationToken)
    {
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteSolutionAsync(SolutionFile, [AppProject], cancellationToken);
        _ = await tree.WriteProjectAsync(
            AppProject,
            $"""
            <ItemGroup>
              <PackageReference Include="{Json}" Version="{JsonVersion}" />
              <PackageReference Include="{Polly}"><Version>{PollyVersion}</Version></PackageReference>
            </ItemGroup>
            """,
            cancellationToken);

        var count = await ConvertAsync(tree, new(), cancellationToken);
        var project = await tree.LoadAsync(AppProject, cancellationToken);
        var packages = await tree.LoadAsync(PackagesFile, cancellationToken);

        await Assert.That(count).IsEqualTo(1);
        await Assert.That(ReferenceVersions(project)).IsEmpty();
        await Assert.That(PackageVersions(packages)).IsEquivalentTo([(string.Empty, Json, JsonVersion), (string.Empty, Polly, PollyVersion)]);
        await Assert.That(Property(packages, "ManagePackageVersionsCentrally")).IsEqualTo("true");
    }

    /// <summary>Verifies that a floating version is resolved to the highest matching published version.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_FloatingVersion_UsesHighestMatch(CancellationToken cancellationToken)
    {
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteSolutionAsync(SolutionFile, [AppProject], cancellationToken);
        _ = await tree.WriteProjectAsync(AppProject, $"""<ItemGroup><PackageReference Include="{Json}" Version="12.*" /></ItemGroup>""", cancellationToken);
        var resolver = new FakePackageVersionResolver().Publish(Json, "12.0.1", "12.0.3", JsonVersion);

        _ = await ConvertAsync(tree, resolver, cancellationToken);
        var packages = await tree.LoadAsync(PackagesFile, cancellationToken);

        await Assert.That(PackageVersions(packages)).IsEquivalentTo([(string.Empty, Json, "12.0.3")]);
    }

    /// <summary>Verifies that a plain version is used as written without asking the package source.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_PlainVersion_DoesNotQueryPackageSource(CancellationToken cancellationToken)
    {
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteSolutionAsync(SolutionFile, [AppProject], cancellationToken);
        _ = await tree.WriteProjectAsync(AppProject, JsonReference, cancellationToken);
        var resolver = new FakePackageVersionResolver();

        _ = await ConvertAsync(tree, resolver, cancellationToken);

        await Assert.That(resolver.Requests).IsEmpty();
    }

    /// <summary>Verifies that a version held in a property of the same project is read.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_VersionFromProperty_ReadsPropertyValue(CancellationToken cancellationToken)
    {
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteSolutionAsync(SolutionFile, [AppProject], cancellationToken);
        _ = await tree.WriteProjectAsync(
            AppProject,
            $"""
            <PropertyGroup><JsonVersion>{JsonVersion}</JsonVersion></PropertyGroup>
            <ItemGroup><PackageReference Include="{Json}" Version="$(JsonVersion)" /></ItemGroup>
            """,
            cancellationToken);

        _ = await ConvertAsync(tree, new(), cancellationToken);
        var packages = await tree.LoadAsync(PackagesFile, cancellationToken);

        await Assert.That(PackageVersions(packages)).IsEquivalentTo([(string.Empty, Json, JsonVersion)]);
    }

    /// <summary>Verifies that a version that cannot be read stays in the project, with a warning.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_UnreadableVersion_LeavesReferenceAndWarns(CancellationToken cancellationToken)
    {
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteSolutionAsync(SolutionFile, [AppProject], cancellationToken);
        _ = await tree.WriteProjectAsync(AppProject, $"""<ItemGroup><PackageReference Include="{Json}" Version="$(DefinedElsewhere)" /></ItemGroup>""", cancellationToken);
        await using var log = new StringWriter();

        _ = await new CentralPackageConverter(new FakePackageVersionResolver(), new(), log).ConvertAsync(tree.Root, cancellationToken);
        var project = await tree.LoadAsync(AppProject, cancellationToken);

        await Assert.That(ReferenceVersions(project)).IsEquivalentTo([(Json, "$(DefinedElsewhere)")]);
        await Assert.That(log.ToString()).Contains("warning:");
    }

    /// <summary>Verifies that a reference without a version is already central and is left alone.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_ReferenceWithoutVersion_IsNotAdded(CancellationToken cancellationToken)
    {
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteSolutionAsync(SolutionFile, [AppProject], cancellationToken);
        _ = await tree.WriteProjectAsync(AppProject, $"""<ItemGroup><PackageReference Include="{Json}" /></ItemGroup>""", cancellationToken);

        _ = await ConvertAsync(tree, new(), cancellationToken);
        var packages = await tree.LoadAsync(PackagesFile, cancellationToken);

        await Assert.That(PackageVersions(packages)).IsEmpty();
    }

    /// <summary>Verifies that two projects with different versions of a package share the higher one.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_TwoProjectsDifferentVersions_KeepsHighest(CancellationToken cancellationToken)
    {
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteSolutionAsync(SolutionFile, [AppProject, LibProject], cancellationToken);
        _ = await tree.WriteProjectAsync(AppProject, $"""<ItemGroup><PackageReference Include="{Json}" Version="12.0.1" /></ItemGroup>""", cancellationToken);
        _ = await tree.WriteProjectAsync(LibProject, JsonReference, cancellationToken);

        _ = await ConvertAsync(tree, new(), cancellationToken);
        var packages = await tree.LoadAsync(PackagesFile, cancellationToken);

        await Assert.That(PackageVersions(packages)).IsEquivalentTo([(string.Empty, Json, JsonVersion)]);
    }

    /// <summary>Verifies that a conditional version goes under the condition, and is dropped when it matches the unconditional one.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_ConditionalItemGroup_WritesConditionalEntry(CancellationToken cancellationToken)
    {
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteSolutionAsync(SolutionFile, [AppProject], cancellationToken);
        _ = await tree.WriteProjectAsync(
            AppProject,
            $"""
            {JsonReference}
            <ItemGroup Condition="{WindowsCondition}">
              <PackageReference Include="{Json}" Version="{JsonVersion}" />
              <PackageReference Include="{Polly}" Version="{PollyVersion}" />
            </ItemGroup>
            """,
            cancellationToken);

        _ = await ConvertAsync(tree, new(), cancellationToken);
        var packages = await tree.LoadAsync(PackagesFile, cancellationToken);

        await Assert.That(PackageVersions(packages)).IsEquivalentTo([(string.Empty, Json, JsonVersion), (WindowsCondition, Polly, PollyVersion)]);
    }

    /// <summary>Verifies that packages in a version group share a version property set to the highest version.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_GroupedPackages_ShareVersionProperty(CancellationToken cancellationToken)
    {
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteSolutionAsync(SolutionFile, [AppProject], cancellationToken);
        _ = await tree.WriteProjectAsync(
            AppProject,
            """<ItemGroup><PackageReference Include="Splat" Version="15.1.1" /><PackageReference Include="Splat.Drawing" Version="15.2.0" /></ItemGroup>""",
            cancellationToken);
        var rules = new ConversionRules { Groups = [new("Splat", "SplatVersion", false, true)] };

        _ = await new CentralPackageConverter(new FakePackageVersionResolver(), rules, TextWriter.Null).ConvertAsync(tree.Root, cancellationToken);
        var packages = await tree.LoadAsync(PackagesFile, cancellationToken);

        await Assert.That(PackageVersions(packages)).IsEquivalentTo([(string.Empty, "Splat", "$(SplatVersion)"), (string.Empty, "Splat.Drawing", "$(SplatVersion)")]);
        await Assert.That(Property(packages, "SplatVersion")).IsEqualTo("15.2.0");
    }

    /// <summary>Verifies that an existing central entry is updated rather than duplicated.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_ExistingPackagesFile_UpdatesEntryInPlace(CancellationToken cancellationToken)
    {
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteSolutionAsync(SolutionFile, [AppProject], cancellationToken);
        _ = await tree.WriteAsync(
            PackagesFile,
            $"""<Project><ItemGroup><PackageVersion Include="{Json}" Version="12.0.1" /><PackageVersion Include="Other" Version="1.0.0" /></ItemGroup></Project>""",
            cancellationToken);
        _ = await tree.WriteProjectAsync(AppProject, JsonReference, cancellationToken);

        _ = await ConvertAsync(tree, new(), cancellationToken);
        var packages = await tree.LoadAsync(PackagesFile, cancellationToken);

        await Assert.That(PackageVersions(packages)).IsEquivalentTo([(string.Empty, Json, JsonVersion), (string.Empty, "Other", "1.0.0")]);
    }

    /// <summary>Verifies that a <c>Directory.Build.props</c> inside the folder is converted and one above it is left alone.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_BuildProps_OnlyChangesFilesInsideFolder(CancellationToken cancellationToken)
    {
        const string outside = $"""<Project><ItemGroup><PackageReference Include="{Polly}" Version="{PollyVersion}" /></ItemGroup></Project>""";
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteAsync(BuildPropsFile, outside, cancellationToken);
        _ = await tree.WriteAsync($"{SourceFolder}/{BuildPropsFile}", $"<Project>{JsonReference}</Project>", cancellationToken);
        _ = await tree.WriteSolutionAsync($"{SourceFolder}/{SolutionFile}", [AppProject], cancellationToken);
        _ = await tree.WriteProjectAsync($"{SourceFolder}/{AppProject}", string.Empty, cancellationToken);

        _ = await new CentralPackageConverter(new FakePackageVersionResolver(), new(), TextWriter.Null).ConvertAsync(tree.Resolve(SourceFolder), cancellationToken);
        var packages = await tree.LoadAsync($"{SourceFolder}/{PackagesFile}", cancellationToken);

        await Assert.That(PackageVersions(packages)).IsEquivalentTo([(string.Empty, Json, JsonVersion)]);
        await Assert.That(await File.ReadAllTextAsync(tree.Resolve(BuildPropsFile), cancellationToken)).IsEqualTo(outside);
    }

    /// <summary>Verifies that solutions inside build output folders are ignored.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ConvertAsync_SolutionInBinFolder_IsSkipped(CancellationToken cancellationToken)
    {
        using var tree = new TemporarySourceTree();
        _ = await tree.WriteSolutionAsync($"{BinFolder}/{SolutionFile}", [AppProject], cancellationToken);
        _ = await tree.WriteProjectAsync($"{BinFolder}/{AppProject}", JsonReference, cancellationToken);

        var count = await ConvertAsync(tree, new(), cancellationToken);

        await Assert.That(count).IsEqualTo(0);
        await Assert.That(File.Exists(tree.Resolve($"{BinFolder}/{PackagesFile}"))).IsFalse();
    }

    /// <summary>Runs the converter over the whole tree with no version groups.</summary>
    /// <param name="tree">The source tree.</param>
    /// <param name="resolver">The version resolver.</param>
    /// <param name="cancellationToken">Cancels the conversion.</param>
    /// <returns>The number of solutions converted.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task<int> ConvertAsync(TemporarySourceTree tree, FakePackageVersionResolver resolver, CancellationToken cancellationToken) =>
        new CentralPackageConverter(resolver, new(), TextWriter.Null).ConvertAsync(tree.Root, cancellationToken);

    /// <summary>Reads the central package versions with the condition of their item group.</summary>
    /// <param name="packages">The packages file.</param>
    /// <returns>The condition, package ID and version of each entry.</returns>
    private static List<(string Condition, string Include, string Version)> PackageVersions(XDocument packages)
    {
        var entries = new List<(string Condition, string Include, string Version)>();
        foreach (var item in packages.Descendants(PackageVersionItem))
        {
            var condition = (string?)item.Parent?.Attribute("Condition") ?? string.Empty;
            entries.Add((condition, (string)item.Attribute("Include")!, (string)item.Attribute(VersionMetadata)!));
        }

        return entries;
    }

    /// <summary>Reads the versions still written on package references.</summary>
    /// <param name="project">The project file.</param>
    /// <returns>The package ID and version of each reference that has one.</returns>
    private static List<(string Include, string Version)> ReferenceVersions(XDocument project)
    {
        var entries = new List<(string Include, string Version)>();
        foreach (var item in project.Descendants(PackageReferenceItem))
        {
            var version = (string?)item.Attribute(VersionMetadata) ?? (string?)item.Element(VersionMetadata);
            if (version is not null)
            {
                entries.Add(((string)item.Attribute("Include")!, version));
            }
        }

        return entries;
    }

    /// <summary>Reads the last value of a property.</summary>
    /// <param name="document">The MSBuild file.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The value, or <see langword="null"/> when the property is missing.</returns>
    private static string? Property(XDocument document, string name)
    {
        string? value = null;
        foreach (var element in document.Descendants(name))
        {
            value = element.Value;
        }

        return value;
    }
}
