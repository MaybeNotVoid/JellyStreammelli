using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.DirectStream.Models;

public sealed class ResolveRequestDto
{
    [JsonPropertyName("site")]
    public string Site { get; set; } = string.Empty;

    [JsonPropertyName("payload")]
    public JsonElement Payload { get; set; }

    [JsonPropertyName("season")]
    public int? Season { get; set; }

    [JsonPropertyName("episode")]
    public int? Episode { get; set; }
}

public sealed class ResolveResponseDto
{
    [JsonPropertyName("sessionId")]
    public string SessionId { get; set; } = string.Empty;

    [JsonPropertyName("playlistUrl")]
    public string PlaylistUrl { get; set; } = string.Empty;

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "hls";

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("year")]
    public string? Year { get; set; }

    [JsonPropertyName("mediaType")]
    public string MediaType { get; set; } = "movie";

    [JsonPropertyName("season")]
    public int Season { get; set; }

    [JsonPropertyName("episode")]
    public int Episode { get; set; }

    [JsonPropertyName("episodeName")]
    public string? EpisodeName { get; set; }

    [JsonPropertyName("posterUrl")]
    public string? PosterUrl { get; set; }
}

public sealed class ResolvedStreamResult
{
    public string RemoteSessionId { get; set; } = string.Empty;

    public string Kind { get; set; } = "hls";

    public string Url { get; set; } = string.Empty;

    public string? ManifestContent { get; set; }

    public Dictionary<string, string> Headers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> Cookies { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool HasDrm { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Year { get; set; }

    public string MediaType { get; set; } = "movie";

    public int Season { get; set; }

    public int Episode { get; set; }

    public string? EpisodeName { get; set; }

    public string? PosterUrl { get; set; }
}

public sealed class ProviderHealthDto
{
    [JsonPropertyName("healthy")]
    public bool Healthy { get; set; }

    [JsonPropertyName("baseUrl")]
    public string BaseUrl { get; set; } = string.Empty;

    [JsonPropertyName("circuitState")]
    public string CircuitState { get; set; } = "Closed";

    [JsonPropertyName("availableSites")]
    public IReadOnlyList<string> AvailableSites { get; set; } = [];

    [JsonPropertyName("error")]
    public string? Error { get; set; }

    [JsonPropertyName("uiRegistered")]
    public bool UiRegistered { get; set; }

    [JsonPropertyName("uiStatus")]
    public string UiStatus { get; set; } = string.Empty;
}

public sealed class HealthCheckOverrideDto
{
    [JsonPropertyName("baseUrl")]
    public string? BaseUrl { get; set; }

    [JsonPropertyName("apiKey")]
    public string? ApiKey { get; set; }
}

public sealed class ClientConfigDto
{
    [JsonPropertyName("enableSeerrFinModalButton")]
    public bool EnableSeerrFinModalButton { get; set; }

    [JsonPropertyName("enableSearchStreamingRow")]
    public bool EnableSearchStreamingRow { get; set; }

    [JsonPropertyName("enableSidebarStreamingSection")]
    public bool EnableSidebarStreamingSection { get; set; }

    [JsonPropertyName("enableTvSeriesSupport")]
    public bool EnableTvSeriesSupport { get; set; }

    [JsonPropertyName("preferAnimeSubIta")]
    public bool PreferAnimeSubIta { get; set; }

    [JsonPropertyName("enabledSites")]
    public IReadOnlyList<string> EnabledSites { get; set; } = [];
}
