namespace Jellyfin.Plugin.DirectStream.Models;

public sealed class MatchRequestDto
{
    public string? TmdbId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? OriginalTitle { get; set; }

    public string? Year { get; set; }

    /// <summary>
    /// "movie" or "tv".
    /// </summary>
    public string MediaType { get; set; } = "movie";
}

public sealed class MatchResponseDto
{
    public bool Available { get; set; }

    public double Confidence { get; set; }

    public SearchResultItem? BestMatch { get; set; }

    public IReadOnlyList<SearchResultItem> Alternatives { get; set; } = [];
}
