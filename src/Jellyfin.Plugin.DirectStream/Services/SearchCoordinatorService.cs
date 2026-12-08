using System.Collections.Concurrent;
using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Providers;
using Jellyfin.Plugin.DirectStream.Resilience;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DirectStream.Services;

/// <summary>
/// Coordinates multi-site VibraVid searches with:
/// - Bounded LRU cache
/// - In-flight request coalescing (prevents thundering herd on duplicate queries)
/// - Bulkhead concurrency cap (SemaphoreSlim)
/// - Partial failure tolerance (one failing site does not break other sites)
/// </summary>
public sealed class SearchCoordinatorService
{
    private readonly IStreamProvider _provider;
    private readonly IConfigurationProvider _configProvider;
    private readonly MediaMatcherService _matcher;
    private readonly ILogger<SearchCoordinatorService> _logger;

    private readonly BoundedLruCache<string, SearchResponseDto> _cache;
    private readonly ConcurrentDictionary<string, Lazy<Task<SearchResponseDto>>> _inFlight = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _bulkhead;

    public SearchCoordinatorService(
        IStreamProvider provider,
        IConfigurationProvider configProvider,
        MediaMatcherService matcher,
        ILogger<SearchCoordinatorService> logger,
        Func<DateTimeOffset>? clock = null)
    {
        _provider = provider;
        _configProvider = configProvider;
        _matcher = matcher;
        _logger = logger;
        _cache = new BoundedLruCache<string, SearchResponseDto>(256, StringComparer.Ordinal, clock);
        var minParallel = Math.Max(configProvider.Current.MaxConcurrentSearches, configProvider.Current.GetEnabledSites().Count);
        _bulkhead = new SemaphoreSlim(Math.Clamp(minParallel, 4, 16));
    }

    public Task<SearchResponseDto> SearchAsync(string query, CancellationToken cancellationToken) =>
        SearchAsync(query, null, cancellationToken);

    public async Task<SearchResponseDto> SearchAsync(string query, string? siteFilter, CancellationToken cancellationToken)
    {
        var cleaned = (query ?? string.Empty).Trim();
        if (cleaned.Length < 2)
        {
            return new SearchResponseDto { Query = cleaned };
        }

        var config = _configProvider.Current;
        var enabledSites = config.GetEnabledSites();
        IReadOnlyList<string> sites = enabledSites;
        if (!string.IsNullOrWhiteSpace(siteFilter))
        {
            var wanted = siteFilter.Trim().ToLowerInvariant();
            if (enabledSites.Contains(wanted, StringComparer.OrdinalIgnoreCase))
            {
                sites = [wanted];
            }
        }

        var cacheKey = BuildCacheKey(cleaned, sites, config.EnableTvSeriesSupport);

        if (_cache.TryGet(cacheKey, out var cached))
        {
            return new SearchResponseDto
            {
                Query = cached.Query,
                Items = cached.Items,
                Warnings = cached.Warnings,
                FromCache = true
            };
        }

        var lazyTask = _inFlight.GetOrAdd(
            cacheKey,
            _ => new Lazy<Task<SearchResponseDto>>(() => ExecuteSearchCoreAsync(cleaned, sites, config.EnableTvSeriesSupport, cacheKey)));

        try
        {
            return await lazyTask.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (lazyTask.IsValueCreated && lazyTask.Value.IsCompleted)
            {
                _inFlight.TryRemove(cacheKey, out _);
            }
        }
    }

    public async Task<MatchResponseDto> MatchAsync(MatchRequestDto request, CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.EnableTvSeriesSupport && string.Equals(request.MediaType, "tv", StringComparison.OrdinalIgnoreCase))
        {
            return new MatchResponseDto { Available = false };
        }

        var primarySearch = await SearchAsync(request.Title, cancellationToken).ConfigureAwait(false);
        var match = _matcher.Match(request, primarySearch.Items, config.PreferAnimeSubIta);
        if (match.Available)
        {
            return match;
        }

        if (!string.IsNullOrWhiteSpace(request.OriginalTitle)
            && !string.Equals(request.OriginalTitle.Trim(), request.Title.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            var altSearch = await SearchAsync(request.OriginalTitle, cancellationToken).ConfigureAwait(false);
            return _matcher.Match(request, altSearch.Items, config.PreferAnimeSubIta);
        }

        return match;
    }

    private async Task<SearchResponseDto> ExecuteSearchCoreAsync(
        string query,
        IReadOnlyList<string> sites,
        bool allowTv,
        string cacheKey)
    {
        var config = _configProvider.Current;
        var allItems = new List<SearchResultItem>();
        var warnings = new List<string>();
        var tasks = new List<Task<(string Site, IReadOnlyList<SearchResultItem>? Items, string? Warning)>>(sites.Count);

        foreach (var site in sites)
        {
            tasks.Add(SearchSingleSiteAsync(site, query));
        }

        var outcomes = await Task.WhenAll(tasks).ConfigureAwait(false);
        foreach (var outcome in outcomes)
        {
            if (outcome.Warning is not null)
            {
                warnings.Add(outcome.Warning);
            }

            if (outcome.Items is not null)
            {
                foreach (var item in outcome.Items)
                {
                    if (!allowTv && !item.IsMovie)
                    {
                        continue;
                    }

                    allItems.Add(item);
                }
            }
        }

        var deduped = PrioritizeResults(Deduplicate(allItems), config.PreferAnimeSubIta);
        var response = new SearchResponseDto
        {
            Query = query,
            Items = deduped,
            Warnings = warnings,
            FromCache = false
        };

        // Cache only when at least one site succeeded cleanly (do not cache total outages)
        if (deduped.Count > 0 || warnings.Count < sites.Count)
        {
            _cache.Set(cacheKey, response, TimeSpan.FromSeconds(config.CacheTtlSeconds));
        }

        return response;
    }

    private async Task<(string Site, IReadOnlyList<SearchResultItem>? Items, string? Warning)> SearchSingleSiteAsync(
        string site,
        string query)
    {
        var acquired = false;
        try
        {
            acquired = await _bulkhead.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            if (!acquired)
            {
                return (site, null, $"{site}: busy (concurrency limit reached)");
            }

            var results = await _provider.SearchAsync(site, query, CancellationToken.None).ConfigureAwait(false);
            return (site, results, null);
        }
        catch (ProviderException ex)
        {
            _logger.LogWarning("DirectStream search failed for site {Site}: {Message}", site, ex.Message);
            return (site, null, $"{site}: {ex.Message}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "DirectStream unexpected search error for site {Site}", site);
            return (site, null, $"{site}: unexpected error");
        }
        finally
        {
            if (acquired)
            {
                _bulkhead.Release();
            }
        }
    }

    private static IReadOnlyList<SearchResultItem> Deduplicate(List<SearchResultItem> items)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var output = new List<SearchResultItem>(items.Count);

        foreach (var item in items)
        {
            var key = $"{item.Site}:{item.MediaType}:{item.Id}";
            if (seen.Add(key))
            {
                output.Add(item);
            }
        }

        return output;
    }

    private static IReadOnlyList<SearchResultItem> PrioritizeResults(
        IReadOnlyList<SearchResultItem> items,
        bool preferAnimeSubIta)
    {
        if (!preferAnimeSubIta || items.Count <= 1 || !items.Any(i => i.IsAnime))
        {
            return items;
        }

        // Stable ordering: Anime SUB ITA first, then general/multi-audio providers, then ITA dubbed anime
        return items
            .Select((item, index) => (item, index, tier: item.IsAnime ? (item.IsDub ? 2 : 0) : (item.IsDub ? 2 : 1)))
            .OrderBy(x => x.tier)
            .ThenBy(x => x.index)
            .Select(x => x.item)
            .ToArray();
    }

    private static string BuildCacheKey(string query, IReadOnlyList<string> sites, bool allowTv) =>
        $"{string.Join('|', sites)}::{(allowTv ? "all" : "movie")}::{query.ToLowerInvariant()}";
}
