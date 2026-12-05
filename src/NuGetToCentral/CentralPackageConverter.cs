// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;

namespace NuGetToCentral;

/// <summary>Converts every solution under a folder to central package management.</summary>
internal sealed class CentralPackageConverter
{
    /// <summary>The file that holds the central package versions.</summary>
    private const string PackagesFileName = "Directory.Packages.props";

    /// <summary>The file whose package references apply to every project below it.</summary>
    private const string BuildPropsFileName = "Directory.Build.props";

    /// <summary>Reads and rewrites package references.</summary>
    private readonly ProjectPackageScanner _scanner;

    /// <summary>Receives progress and warnings.</summary>
    private readonly TextWriter _log;

    /// <summary>Initializes a new instance of the <see cref="CentralPackageConverter"/> class.</summary>
    /// <param name="resolver">Resolves floating and other open version ranges.</param>
    /// <param name="rules">The conversion rules.</param>
    /// <param name="log">Receives progress and warnings.</param>
    public CentralPackageConverter(IPackageVersionResolver resolver, ConversionRules rules, TextWriter log)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(log);

        _scanner = new(resolver, rules, log);
        _log = log;
    }

    /// <summary>Converts the solutions under a folder.</summary>
    /// <param name="rootFolder">The folder to search for <c>.sln</c> and <c>.slnx</c> files.</param>
    /// <param name="cancellationToken">Cancels the conversion before any file is written.</param>
    /// <returns>The number of solutions converted.</returns>
    internal async Task<int> ConvertAsync(string rootFolder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootFolder);
        var root = Path.GetFullPath(rootFolder);

        // A private collection, so files loaded by an earlier run in the same process are not reused stale.
        using var collection = new ProjectCollection();
        var solutionFiles = new List<(string SolutionPath, List<string> Files)>();
        var uniqueFiles = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var solutionPath in FindSolutions(root))
        {
            var files = CollectFiles(solutionPath, root);
            solutionFiles.Add((solutionPath, files));
            foreach (var file in files)
            {
                if (seen.Add(file))
                {
                    uniqueFiles.Add(file);
                }
            }
        }

        // A project in several solutions is read once, because its versions are gone from memory after the first read.
        var scanned = new Dictionary<string, ScannedFile?>(StringComparer.Ordinal);
        foreach (var file in uniqueFiles)
        {
            scanned[file] = await ScanFileAsync(file, collection, cancellationToken).ConfigureAwait(false);
        }

        var solutions = new List<(string PackagesPath, Dictionary<string, Dictionary<string, PackageProjectDetails>> Packages)>();
        foreach (var (solutionPath, files) in solutionFiles)
        {
            var packages = new Dictionary<string, Dictionary<string, PackageProjectDetails>>(StringComparer.Ordinal);
            foreach (var file in files)
            {
                if (scanned[file] is { } result)
                {
                    AddPackages(packages, result.Packages);
                }
            }

            solutions.Add((Path.Combine(Path.GetDirectoryName(solutionPath)!, PackagesFileName), packages));
            await _log.WriteLineAsync($"Read {solutionPath}".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        // Nothing is written until every file has been read, so a cancelled or failed run leaves the tree untouched.
        foreach (var (packagesPath, packages) in solutions)
        {
            PackagesFileWriter.Write(packagesPath, packages, collection);
            await _log.WriteLineAsync($"Wrote {packagesPath}".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        foreach (var result in scanned.Values)
        {
            if (result is { Packages.Count: > 0 })
            {
                result.Project.Save();
            }
        }

        return solutions.Count;
    }

    /// <summary>Finds the solution files under a folder, skipping build output folders.</summary>
    /// <param name="root">The folder.</param>
    /// <returns>The solution paths in a stable order.</returns>
    private static List<string> FindSolutions(string root)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var solutions = new List<string>();
        foreach (var path in Directory.EnumerateFiles(root, "*.sln*", options))
        {
            var extension = Path.GetExtension(path);
            if ((string.Equals(extension, ".sln", StringComparison.OrdinalIgnoreCase) || string.Equals(extension, ".slnx", StringComparison.OrdinalIgnoreCase))
                && !IsInSkippedFolder(root, path))
            {
                solutions.Add(path);
            }
        }

        solutions.Sort(StringComparer.Ordinal);
        return solutions;
    }

    /// <summary>Checks whether a path is inside a build output or tooling folder.</summary>
    /// <param name="root">The search root.</param>
    /// <param name="path">The file path.</param>
    /// <returns><see langword="true"/> when a folder between the root and the file is skipped.</returns>
    private static bool IsInSkippedFolder(string root, string path)
    {
        foreach (var segment in Path.GetRelativePath(root, Path.GetDirectoryName(path)!).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            if (IsBuildOutputOrToolingFolder(segment))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks whether a folder name is one that holds build output or tooling rather than source.</summary>
    /// <param name="name">The folder name.</param>
    /// <returns><see langword="true"/> for <c>bin</c>, <c>obj</c>, <c>.git</c> and <c>node_modules</c>.</returns>
    private static bool IsBuildOutputOrToolingFolder(string name) =>
        name.Equals("bin", StringComparison.OrdinalIgnoreCase)
        || name.Equals("obj", StringComparison.OrdinalIgnoreCase)
        || name.Equals(".git", StringComparison.OrdinalIgnoreCase)
        || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase);

    /// <summary>Lists a solution's MSBuild projects and the <c>Directory.Build.props</c> files that apply to them.</summary>
    /// <param name="solutionPath">The solution file.</param>
    /// <param name="root">The search root; props files above it are left alone.</param>
    /// <returns>The file paths.</returns>
    private static List<string> CollectFiles(string solutionPath, string root)
    {
        var files = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var solution = SolutionFile.Parse(solutionPath);
        foreach (var project in solution.ProjectsInOrder)
        {
            if (project.ProjectType != SolutionProjectType.KnownToBeMSBuildFormat || !File.Exists(project.AbsolutePath))
            {
                continue;
            }

            if (seen.Add(project.AbsolutePath))
            {
                files.Add(project.AbsolutePath);
            }

            for (var directory = Path.GetDirectoryName(project.AbsolutePath); directory is not null && IsWithin(root, directory); directory = Path.GetDirectoryName(directory))
            {
                var props = Path.Combine(directory, BuildPropsFileName);
                if (File.Exists(props) && seen.Add(props))
                {
                    files.Add(props);
                }
            }
        }

        return files;
    }

    /// <summary>Checks whether a directory is the root or below it.</summary>
    /// <param name="root">The root.</param>
    /// <param name="directory">The directory.</param>
    /// <returns><see langword="true"/> when the directory is inside the root.</returns>
    private static bool IsWithin(string root, string directory)
    {
        var relative = Path.GetRelativePath(root, directory);
        return relative == "." || (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative));
    }

    /// <summary>Adds packages to a solution's set, keeping the highest version for each condition.</summary>
    /// <param name="packages">The solution's packages by condition.</param>
    /// <param name="found">The packages from one file.</param>
    private static void AddPackages(Dictionary<string, Dictionary<string, PackageProjectDetails>> packages, List<(string Condition, PackageProjectDetails Package)> found)
    {
        foreach (var (condition, package) in found)
        {
            ref var byName = ref CollectionsMarshal.GetValueRefOrAddDefault(packages, condition, out _);
            byName ??= [with(StringComparer.OrdinalIgnoreCase)];

            ref var current = ref CollectionsMarshal.GetValueRefOrAddDefault(byName, package.PackageVersion.Name, out var exists);
            if (!exists || package.PackageVersion.Version > current!.PackageVersion.Version)
            {
                current = package;
            }
        }
    }

    /// <summary>Reads one MSBuild file.</summary>
    /// <param name="path">The file path.</param>
    /// <param name="collection">The project collection.</param>
    /// <param name="cancellationToken">Cancels version lookups.</param>
    /// <returns>The scan result, or <see langword="null"/> when the file is not valid MSBuild.</returns>
    private async Task<ScannedFile?> ScanFileAsync(string path, ProjectCollection collection, CancellationToken cancellationToken)
    {
        try
        {
            var project = ProjectRootElement.Open(path, collection, preserveFormatting: true);
            var packages = await _scanner.ScanAsync(project, cancellationToken).ConfigureAwait(false);
            return new(project, packages);
        }
        catch (InvalidProjectFileException ex)
        {
            await _log.WriteLineAsync($"warning: skipped {path}: {ex.BaseMessage}".AsMemory(), cancellationToken).ConfigureAwait(false);
            return null;
        }
    }

    /// <summary>An MSBuild file and the packages read from it.</summary>
    /// <param name="Project">The file, with versions removed in memory.</param>
    /// <param name="Packages">The packages and their conditions.</param>
    private sealed record ScannedFile(ProjectRootElement Project, List<(string Condition, PackageProjectDetails Package)> Packages);
}
