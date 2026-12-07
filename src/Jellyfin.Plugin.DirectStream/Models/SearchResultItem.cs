using System.Text.Json;

namespace Jellyfin.Plugin.DirectStream.Models;

/// <summary>
/// Normalized media item returned by a VibraVid search service.
/// </summary>
public sealed class SearchResultItem
{
    public string Id { get; set; } = string.Empty;

    public string Site { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Year { get; set; }

    /// <summary>
    /// Canonical media type: "movie" or "tv".
    /// </summary>
    public string MediaType { get; set; } = "movie";

    public bool IsMovie { get; set; } = true;

    public string? TmdbId { get; set; }

    public string? PosterUrl { get; set; }

    public string? Language { get; set; }

    /// <summary>
    /// Raw VibraVid entry payload forwarded verbatim to /api/remote/seasons/ and /api/remote/resolve/.
    /// </summary>
    public JsonElement Payload { get; set; }
}

public sealed class SearchResponseDto
{
    public string Query { get; set; } = string.Empty;

    public IReadOnlyList<SearchResultItem> Items { get; set; } = [];

    public IReadOnlyList<string> Warnings { get; set; } = [];

    public bool FromCache { get; set; }
}
