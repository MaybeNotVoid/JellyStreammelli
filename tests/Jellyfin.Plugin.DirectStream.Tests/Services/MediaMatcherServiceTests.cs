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
}
