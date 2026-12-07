using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.DirectStream.Models;

public sealed class MatchRequestDto
{
    [JsonPropertyName("tmdbId")]
    public string? TmdbId { get; set; }

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("originalTitle")]
    public string? OriginalTitle { get; set; }

    [JsonPropertyName("year")]
    public string? Year { get; set; }

    [JsonPropertyName("mediaType")]
    public string MediaType { get; set; } = "movie";
}

public sealed class MatchResponseDto
{
    [JsonPropertyName("available")]
    public bool Available { get; set; }

    [JsonPropertyName("confidence")]
    public double Confidence { get; set; }

    [JsonPropertyName("bestMatch")]
    public SearchResultItem? BestMatch { get; set; }

    [JsonPropertyName("alternatives")]
    public IReadOnlyList<SearchResultItem> Alternatives { get; set; } = [];
}
