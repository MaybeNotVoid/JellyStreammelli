using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Services;
using Xunit;

namespace Jellyfin.Plugin.DirectStream.Tests.Services;

public sealed class MediaMatcherServiceTests
{
    private readonly MediaMatcherService _matcher = new();

    [Fact]
    public void Match_ExactTmdbIdTakesPriorityOverSimilarTitle()
    {
        var req = new MatchRequestDto { TmdbId = "157336", Title = "Interstellar", Year = "2014", MediaType = "movie" };
        var candidates = new[]
        {
            new SearchResultItem { Id = "1", Site = "streamingcommunity", Title = "Interstellar", Year = "2014", MediaType = "movie", TmdbId = "999999" },
            new SearchResultItem { Id = "2", Site = "streamingcommunity", Title = "Interstellar (ITA)", Year = "2014", MediaType = "movie", TmdbId = "157336" }
        };

        var result = _matcher.Match(req, candidates);

        Assert.True(result.Available);
        Assert.Equal(1.0, result.Confidence);
        Assert.Equal("2", result.BestMatch?.Id);
    }

    [Fact]
    public void Match_RejectsWrongMediaTypeAndUnrelatedTitle()
    {
        var req = new MatchRequestDto { Title = "Dune: Parte Due", Year = "2024", MediaType = "movie" };
        var candidates = new[]
        {
            new SearchResultItem { Id = "1", Site = "streamingcommunity", Title = "Dune: Parte Due", Year = "2024", MediaType = "tv" },
            new SearchResultItem { Id = "2", Site = "streamingcommunity", Title = "Un Altro Film Completamente Diverso", Year = "2024", MediaType = "movie" }
        };

        var result = _matcher.Match(req, candidates);

        Assert.False(result.Available);
        Assert.Null(result.BestMatch);
    }

    [Fact]
    public void Match_PrioritizesAnimeSubItaOverDubbedAndGeneralProviders()
    {
        var req = new MatchRequestDto { TmdbId = "73223", Title = "Black Clover", Year = "2017", MediaType = "tv" };
        var candidates = new[]
        {
            new SearchResultItem { Id = "sc-1", Site = "streamingcommunity", Title = "Black Clover", Year = "2017", MediaType = "tv", TmdbId = "73223", IsAnime = false, IsDub = false },
            new SearchResultItem { Id = "au-ita", Site = "animeunity", Title = "Black Clover (ITA)", Year = "2017", MediaType = "tv", IsAnime = true, IsDub = true, AudioLabel = "ITA" },
            new SearchResultItem { Id = "au-sub", Site = "animeunity", Title = "Black Clover", Year = "2017", MediaType = "tv", IsAnime = true, IsDub = false, AudioLabel = "SUB ITA" }
        };

        var result = _matcher.Match(req, candidates, preferAnimeSubIta: true);

        Assert.True(result.Available);
        Assert.Equal("au-sub", result.BestMatch?.Id);
        Assert.Contains(result.Alternatives, a => a.Id == "au-ita");
        Assert.Contains(result.Alternatives, a => a.Id == "sc-1");
    }
}
