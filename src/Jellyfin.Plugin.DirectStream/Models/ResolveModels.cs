using System.Text.Json;

namespace Jellyfin.Plugin.DirectStream.Models;

public sealed class ResolveRequestDto
{
    public string Site { get; set; } = string.Empty;

    public JsonElement Payload { get; set; }

    public int? Season { get; set; }

    public int? Episode { get; set; }
}

public sealed class ResolveResponseDto
{
    public string SessionId { get; set; } = string.Empty;

    public string PlaylistUrl { get; set; } = string.Empty;

    /// <summary>
    /// Normalized stream kind: "hls", "mp4", or "dash".
    /// </summary>
    public string Kind { get; set; } = "hls";

    public string Title { get; set; } = string.Empty;

    public string? Year { get; set; }

    public string MediaType { get; set; } = "movie";

    public int Season { get; set; }

    public int Episode { get; set; }

    public string? EpisodeName { get; set; }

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
    public bool Healthy { get; set; }

    public string BaseUrl { get; set; } = string.Empty;

    public string CircuitState { get; set; } = "Closed";

    public IReadOnlyList<string> AvailableSites { get; set; } = [];

    public string? Error { get; set; }
}
