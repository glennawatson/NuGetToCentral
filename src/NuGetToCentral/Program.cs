// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Microsoft.Build.Locator;

namespace NuGetToCentral;

/// <summary>The command line entry point.</summary>
internal static class Program
{
    /// <summary>The exit code for a successful run.</summary>
    private const int Success = 0;

    /// <summary>The exit code for bad arguments.</summary>
    private const int UsageError = 1;

    /// <summary>Converts the solutions under the folder named on the command line.</summary>
    /// <param name="args">The command line arguments.</param>
    /// <returns>The process exit code.</returns>
    internal static async Task<int> Main(string[] args)
    {
        var helpRequested = args is ["-h" or "--help" or "-?"];
        if (helpRequested || args.Length != 1)
        {
            var output = helpRequested ? Console.Out : Console.Error;
            await output.WriteLineAsync("Usage: nuget-to-central <folder>").ConfigureAwait(false);
            await output.WriteLineAsync("Moves package versions from every project under <folder> into a Directory.Packages.props next to each solution.").ConfigureAwait(false);
            return helpRequested ? Success : UsageError;
        }

        if (!Directory.Exists(args[0]))
        {
            await Console.Error.WriteLineAsync($"Folder not found: {args[0]}").ConfigureAwait(false);
            return UsageError;
        }

        // MSBuild must be located before any method that uses its types is compiled.
        _ = MSBuildLocator.RegisterDefaults();

        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };

        await ConvertAsync(args[0], cancellation.Token).ConfigureAwait(false);
        return Success;
    }

    /// <summary>Runs the conversion. Kept separate so the MSBuild types load only after MSBuild is located.</summary>
    /// <param name="folder">The folder to convert.</param>
    /// <param name="cancellationToken">Cancels the conversion.</param>
    /// <returns>A task that completes when the files are written.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task ConvertAsync(string folder, CancellationToken cancellationToken)
    {
        using var resolver = new NuGetPackageVersionResolver();
        var converter = new CentralPackageConverter(resolver, ConversionRules.ReactiveUI, Console.Out);
        var count = await converter.ConvertAsync(folder, cancellationToken).ConfigureAwait(false);
        await Console.Out.WriteLineAsync($"Converted {count} solution(s).".AsMemory(), cancellationToken).ConfigureAwait(false);
    }
}
