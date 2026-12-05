// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace NuGetToCentral.Tests;

/// <summary>A folder of solution and project files under the temporary folder, deleted when disposed.</summary>
internal sealed class TemporarySourceTree : IDisposable
{
    /// <summary>The attribute that holds a project path in an <c>.slnx</c> file.</summary>
    private const string PathAttribute = "Path";

    /// <summary>Initializes a new instance of the <see cref="TemporarySourceTree"/> class.</summary>
    internal TemporarySourceTree()
    {
        Root = Path.Combine(Path.GetTempPath(), "nuget-to-central-tests", Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(Root);
    }

    /// <summary>Gets the folder path.</summary>
    internal string Root { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    /// <summary>Writes a file below the folder, creating its directories.</summary>
    /// <param name="relativePath">The path relative to the folder, using forward slashes.</param>
    /// <param name="content">The file content.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The full path.</returns>
    internal async Task<string> WriteAsync(string relativePath, string content, CancellationToken cancellationToken)
    {
        var path = Resolve(relativePath);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content, cancellationToken);
        return path;
    }

    /// <summary>Writes an SDK-style project with the given package references.</summary>
    /// <param name="relativePath">The project path relative to the folder.</param>
    /// <param name="body">The XML inside the <c>Project</c> element.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The full path.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Task<string> WriteProjectAsync(string relativePath, string body, CancellationToken cancellationToken) =>
        WriteAsync(relativePath, $"<Project Sdk=\"Microsoft.NET.Sdk\">\n{body}\n</Project>\n", cancellationToken);

    /// <summary>Writes an <c>.slnx</c> solution listing projects.</summary>
    /// <param name="relativePath">The solution path relative to the folder.</param>
    /// <param name="projectPaths">The project paths relative to the solution.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The full path.</returns>
    internal Task<string> WriteSolutionAsync(string relativePath, string[] projectPaths, CancellationToken cancellationToken)
    {
        var solution = new XElement("Solution");
        foreach (var project in projectPaths)
        {
            solution.Add(new XElement("Project", new XAttribute(PathAttribute, project)));
        }

        return WriteAsync(relativePath, solution.ToString(), cancellationToken);
    }

    /// <summary>Loads an XML file below the folder.</summary>
    /// <param name="relativePath">The path relative to the folder.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The document.</returns>
    internal async Task<XDocument> LoadAsync(string relativePath, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(Resolve(relativePath));
        return await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken);
    }

    /// <summary>Turns a relative path with forward slashes into a full path.</summary>
    /// <param name="relativePath">The relative path.</param>
    /// <returns>The full path.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal string Resolve(string relativePath) =>
        Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
