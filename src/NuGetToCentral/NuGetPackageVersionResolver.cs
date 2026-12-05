// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using NuGet.Versioning;
using Polly;
using Polly.Retry;

namespace NuGetToCentral;

/// <summary>Resolves version ranges against the nuget.org package index, retrying transient network failures.</summary>
internal sealed class NuGetPackageVersionResolver : IPackageVersionResolver, IDisposable
{
    /// <summary>The number of retries after a failed request.</summary>
    private const int MaxRetryAttempts = 4;

    /// <summary>The first retry delay in seconds; later retries back off exponentially.</summary>
    private const int FirstRetryDelaySeconds = 2;

    /// <summary>The nuget.org package base address, which lists every published version of a package.</summary>
    private static readonly Uri FlatContainer = new("https://api.nuget.org/v3-flatcontainer/");

    /// <summary>The HTTP client for the package index.</summary>
    private readonly HttpClient _client = new() { BaseAddress = FlatContainer };

    /// <summary>Retries requests that fail with a network error.</summary>
    private readonly ResiliencePipeline _pipeline = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = new PredicateBuilder().Handle<HttpRequestException>(),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            MaxRetryAttempts = MaxRetryAttempts,
            Delay = TimeSpan.FromSeconds(FirstRetryDelaySeconds),
        })
        .Build();

    /// <summary>The published versions of each package, shared by every caller that asks for the same package.</summary>
    private readonly ConcurrentDictionary<string, Lazy<Task<List<NuGetVersion>>>> _versions = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public async Task<NuGetVersion?> ResolveAsync(string packageId, VersionRange range, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        ArgumentNullException.ThrowIfNull(range);

        // The first caller's token runs the shared lookup; later callers only stop waiting on their own token.
        var versions = await _versions
            .GetOrAdd(packageId, static (id, state) => new(() => state.Resolver.GetVersionsAsync(id, state.Token)), (Resolver: this, Token: cancellationToken))
            .Value
            .WaitAsync(cancellationToken)
            .ConfigureAwait(false);

        return range.FindBestMatch(versions);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _client.Dispose();

    /// <summary>Reads every published version of a package.</summary>
    /// <param name="packageId">The package ID.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The versions, or an empty list when the package does not exist.</returns>
    private async Task<List<NuGetVersion>> GetVersionsAsync(string packageId, CancellationToken cancellationToken)
    {
        // The package index uses lower-case IDs in its paths.
        var address = new Uri($"{Uri.EscapeDataString(packageId.ToLowerInvariant())}/index.json", UriKind.Relative);
        var index = await _pipeline.ExecuteAsync(
            static async (state, token) =>
            {
                var (client, address) = state;
                using var response = await client.GetAsync(address, token).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }

                _ = response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync(PackageIndexJsonContext.Default.PackageIndex, token).ConfigureAwait(false);
            },
            (_client, address),
            cancellationToken).ConfigureAwait(false);

        var versions = new List<NuGetVersion>();
        foreach (var text in index?.Versions ?? [])
        {
            if (NuGetVersion.TryParse(text, out var version))
            {
                versions.Add(version);
            }
        }

        return versions;
    }
}
