using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.DirectStream.Models;

/// <summary>
/// Normalized media item returned by a VibraVid search service.
/// Explicit camelCase JsonPropertyName guarantees stable frontend contracts regardless of Jellyfin's global serializer policy.
/// </summary>
public sealed class SearchResultItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("site")]
    public string Site { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("year")]
    public string? Year { get; set; }

    [JsonPropertyName("mediaType")]
    public string MediaType { get; set; } = "movie";

    [JsonPropertyName("isMovie")]
    public bool IsMovie { get; set; } = true;

    [JsonPropertyName("tmdbId")]
    public string? TmdbId { get; set; }

    [JsonPropertyName("posterUrl")]
    public string? PosterUrl { get; set; }

    [JsonPropertyName("language")]
    public string? Language { get; set; }

    [JsonPropertyName("isAnime")]
    public bool IsAnime { get; set; }

    [JsonPropertyName("isDub")]
    public bool IsDub { get; set; }

    [JsonPropertyName("audioLabel")]
    public string? AudioLabel { get; set; }

    [JsonPropertyName("payload")]
    public JsonElement Payload { get; set; }
}

public sealed class SearchResponseDto
{
    [JsonPropertyName("query")]
    public string Query { get; set; } = string.Empty;

    [JsonPropertyName("items")]
    public IReadOnlyList<SearchResultItem> Items { get; set; } = [];

    [JsonPropertyName("warnings")]
    public IReadOnlyList<string> Warnings { get; set; } = [];

    [JsonPropertyName("fromCache")]
    public bool FromCache { get; set; }
}
