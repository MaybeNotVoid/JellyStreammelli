using System.Text.Json;
using Jellyfin.Plugin.DirectStream.Configuration;
using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Providers;
using Jellyfin.Plugin.DirectStream.Services;
using Jellyfin.Plugin.DirectStream.Tests.TestHelpers;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.DirectStream.Tests.Stability;

/// <summary>
/// Infrastructure stability tests verifying request coalescing, concurrency caps,
/// and graceful partial degradation when VibraVid sites fail.
/// </summary>
public sealed class InfrastructureStabilityTests
{
    [Fact]
    public async Task SearchCoordinator_CoalescesDuplicateConcurrentQueriesAndEnforcesBulkhead()
    {
        var config = new PluginConfiguration
        {
            EnabledSitesCsv = "streamingcommunity",
            MaxConcurrentSearches = 2,
            CacheTtlSeconds = 300
        };
        var provider = new CountingSlowProvider(delayMs: 80);
        var coordinator = new SearchCoordinatorService(
            provider,
            new TestConfigProvider(config),
            new MediaMatcherService(),
            NullLogger<SearchCoordinatorService>.Instance);

        var burst = Enumerable.Range(0, 25)
            .Select(_ => coordinator.SearchAsync("Inception", CancellationToken.None))
            .ToArray();

        var results = await Task.WhenAll(burst);

        Assert.All(results, r => Assert.Single(r.Items));
        Assert.Equal(1, provider.TotalCalls);
        Assert.True(provider.MaxObservedConcurrency <= 2);
    }

    [Fact]
    public async Task SearchCoordinator_DegradesGracefullyWhenOneSiteFails()
    {
        var config = new PluginConfiguration
        {
            EnabledSitesCsv = "streamingcommunity,broken_site",
            MaxConcurrentSearches = 4
        };
        var provider = new PartialFailureProvider();
        var coordinator = new SearchCoordinatorService(
            provider,
            new TestConfigProvider(config),
            new MediaMatcherService(),
            NullLogger<SearchCoordinatorService>.Instance);

        var result = await coordinator.SearchAsync("Matrix", CancellationToken.None);

        Assert.Single(result.Items);
        Assert.Equal("streamingcommunity", result.Items[0].Site);
        Assert.Single(result.Warnings);
        Assert.Contains("broken_site", result.Warnings[0]);
    }

    private sealed class CountingSlowProvider : IStreamProvider
    {
        private readonly int _delayMs;
        private int _inFlight;
        public int TotalCalls;
        public int MaxObservedConcurrency;

        public CountingSlowProvider(int delayMs) => _delayMs = delayMs;

        public async Task<IReadOnlyList<SearchResultItem>> SearchAsync(string site, string query, CancellationToken ct)
        {
            Interlocked.Increment(ref TotalCalls);
            var current = Interlocked.Increment(ref _inFlight);
            InterlockedMax(ref MaxObservedConcurrency, current);
            try
            {
                await Task.Delay(_delayMs, ct);
                return [new SearchResultItem { Id = "1", Site = site, Title = query, Year = "2010", MediaType = "movie" }];
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }

        public Task<ProviderHealthDto> CheckHealthAsync(CancellationToken ct) => Task.FromResult(new ProviderHealthDto { Healthy = true });
        public Task<IReadOnlyList<string>> GetAvailableSitesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(["streamingcommunity"]);
        public Task<IReadOnlyList<SeasonItemDto>> GetSeasonsAsync(string site, JsonElement payload, CancellationToken ct) => Task.FromResult<IReadOnlyList<SeasonItemDto>>([]);
        public Task<ResolvedStreamResult> ResolveAsync(string site, JsonElement payload, int? season, int? episode, CancellationToken ct) => Task.FromResult(new ResolvedStreamResult());
        public Task CloseRemoteSessionAsync(string remoteSessionId, CancellationToken ct) => Task.CompletedTask;

        private static void InterlockedMax(ref int target, int candidate)
        {
            int initial, computed;
            do
            {
                initial = target;
                computed = Math.Max(initial, candidate);
            }
            while (Interlocked.CompareExchange(ref target, computed, initial) != initial);
        }
    }

    private sealed class PartialFailureProvider : IStreamProvider
    {
        public Task<IReadOnlyList<SearchResultItem>> SearchAsync(string site, string query, CancellationToken ct)
        {
            if (site == "broken_site")
            {
                throw new ProviderException("Upstream 503", 503, "provider_unreachable");
            }

            return Task.FromResult<IReadOnlyList<SearchResultItem>>([
                new SearchResultItem { Id = "10", Site = site, Title = query, Year = "1999", MediaType = "movie" }
            ]);
        }

        public Task<ProviderHealthDto> CheckHealthAsync(CancellationToken ct) => Task.FromResult(new ProviderHealthDto { Healthy = true });
        public Task<IReadOnlyList<string>> GetAvailableSitesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(["streamingcommunity"]);
        public Task<IReadOnlyList<SeasonItemDto>> GetSeasonsAsync(string site, JsonElement payload, CancellationToken ct) => Task.FromResult<IReadOnlyList<SeasonItemDto>>([]);
        public Task<ResolvedStreamResult> ResolveAsync(string site, JsonElement payload, int? season, int? episode, CancellationToken ct) => Task.FromResult(new ResolvedStreamResult());
        public Task CloseRemoteSessionAsync(string remoteSessionId, CancellationToken ct) => Task.CompletedTask;
    }
}
