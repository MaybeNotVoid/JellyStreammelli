using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.DirectStream.Configuration;

/// <summary>
/// Persisted configuration for DirectStream.
/// Every numeric bound is clamped via <see cref="Normalize"/> to protect Jellyfin stability.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    public string VibraVidBaseUrl { get; set; } = "http://127.0.0.1:8786";

    public string VibraVidApiKey { get; set; } = string.Empty;

    public string EnabledSitesCsv { get; set; } = "streamingcommunity,animeunity,animeworld,raiplay,la7,plutotv";

    public bool EnableSeerrFinModalButton { get; set; } = true;

    public bool EnableSearchStreamingRow { get; set; } = true;

    public bool EnableSidebarStreamingSection { get; set; } = true;

    public bool EnableTvSeriesSupport { get; set; } = true;

    public bool PreferAnimeSubIta { get; set; } = true;

    public int SearchTimeoutSeconds { get; set; } = 15;

    public int ResolveTimeoutSeconds { get; set; } = 35;

    public int ProxyRequestTimeoutSeconds { get; set; } = 25;

    public int MaxConcurrentSearches { get; set; } = 8;

    public int MaxConcurrentStreams { get; set; } = 8;

    public int MaxActiveSessions { get; set; } = 32;

    public int SessionIdleTimeoutMinutes { get; set; } = 90;

    public int CacheTtlSeconds { get; set; } = 600;

    public int CircuitBreakerFailureThreshold { get; set; } = 5;

    public int CircuitBreakerOpenSeconds { get; set; } = 30;

    public bool DeveloperMode { get; set; }

    public int CacheBustCounter { get; set; }

    public IReadOnlyList<string> GetEnabledSites()
    {
        if (string.IsNullOrWhiteSpace(EnabledSitesCsv))
        {
            return ["streamingcommunity"];
        }

        var sites = EnabledSitesCsv
            .Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToArray();

        return sites.Length > 0 ? sites : ["streamingcommunity"];
    }

    public void Normalize()
    {
        VibraVidBaseUrl = string.IsNullOrWhiteSpace(VibraVidBaseUrl)
            ? "http://127.0.0.1:8786"
            : VibraVidBaseUrl.Trim().TrimEnd('/');

        VibraVidApiKey = (VibraVidApiKey ?? string.Empty).Trim();
        EnabledSitesCsv = string.Join(",", GetEnabledSites());

        SearchTimeoutSeconds = Math.Clamp(SearchTimeoutSeconds, 3, 60);
        ResolveTimeoutSeconds = Math.Clamp(ResolveTimeoutSeconds, 5, 90);
        ProxyRequestTimeoutSeconds = Math.Clamp(ProxyRequestTimeoutSeconds, 5, 60);
        MaxConcurrentSearches = Math.Clamp(MaxConcurrentSearches, 1, 16);
        MaxConcurrentStreams = Math.Clamp(MaxConcurrentStreams, 1, 32);
        MaxActiveSessions = Math.Clamp(MaxActiveSessions, 2, 128);
        SessionIdleTimeoutMinutes = Math.Clamp(SessionIdleTimeoutMinutes, 5, 360);
        CacheTtlSeconds = Math.Clamp(CacheTtlSeconds, 30, 3600);
        CircuitBreakerFailureThreshold = Math.Clamp(CircuitBreakerFailureThreshold, 2, 20);
        CircuitBreakerOpenSeconds = Math.Clamp(CircuitBreakerOpenSeconds, 5, 300);
    }
}
