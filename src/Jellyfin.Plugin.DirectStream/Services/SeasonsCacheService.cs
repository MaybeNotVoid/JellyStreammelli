using System.Collections.Concurrent;
using System.Text.Json;
using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Providers;
using Jellyfin.Plugin.DirectStream.Resilience;

namespace Jellyfin.Plugin.DirectStream.Services;

/// <summary>
/// Bounded LRU cache + in-flight request coalescing for TV series season/episode metadata.
/// Prevents repeated slow scraping of long-running shows (e.g., 25+ seasons like South Park).
/// </summary>
public sealed class SeasonsCacheService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);

    private readonly IStreamProvider _provider;
    private readonly BoundedLruCache<string, IReadOnlyList<SeasonItemDto>> _cache = new(128, StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Lazy<Task<IReadOnlyList<SeasonItemDto>>>> _inFlight = new(StringComparer.Ordinal);

    public SeasonsCacheService(IStreamProvider provider)
    {
        _provider = provider;
    }

    public async Task<IReadOnlyList<SeasonItemDto>> GetSeasonsAsync(
        string site,
        JsonElement payload,
        CancellationToken cancellationToken)
    {
        var key = BuildCacheKey(site, payload);
        if (_cache.TryGet(key, out var cached))
        {
            return cached;
        }

        var clonedPayload = payload.Clone();
        var lazy = _inFlight.GetOrAdd(
            key,
            _ => new Lazy<Task<IReadOnlyList<SeasonItemDto>>>(() => FetchAndCacheAsync(site, clonedPayload, key)));

        try
        {
            return await lazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (lazy.IsValueCreated && lazy.Value.IsCompleted)
            {
                _inFlight.TryRemove(key, out _);
            }
        }
    }

    private async Task<IReadOnlyList<SeasonItemDto>> FetchAndCacheAsync(string site, JsonElement payload, string key)
    {
        var seasons = await _provider.GetSeasonsAsync(site, payload, CancellationToken.None).ConfigureAwait(false);
        if (seasons.Count > 0)
        {
            _cache.Set(key, seasons, CacheTtl);
        }

        return seasons;
    }

    private static string BuildCacheKey(string site, JsonElement payload)
    {
        string idPart = string.Empty;
        if (payload.ValueKind == JsonValueKind.Object)
        {
            if (payload.TryGetProperty("id", out var idEl))
            {
                idPart = idEl.ToString();
            }
            else if (payload.TryGetProperty("slug", out var slugEl))
            {
                idPart = slugEl.ToString();
            }
            else if (payload.TryGetProperty("name", out var nameEl))
            {
                idPart = nameEl.ToString();
            }
        }

        if (string.IsNullOrWhiteSpace(idPart))
        {
            idPart = payload.GetRawText();
        }

        return $"{site.Trim().ToLowerInvariant()}::{idPart}";
    }
}
