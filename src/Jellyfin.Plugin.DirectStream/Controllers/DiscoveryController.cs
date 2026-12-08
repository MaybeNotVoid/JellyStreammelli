using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Providers;
using Jellyfin.Plugin.DirectStream.Services;
using Jellyfin.Plugin.DirectStream.Startup;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DirectStream.Controllers;

/// <summary>
/// Authenticated endpoints for client feature flags, VibraVid search, SeerrFin matching,
/// TV season/episode discovery, and admin health checks.
/// </summary>
[ApiController]
[Route("DirectStream")]
public sealed class DiscoveryController : ControllerBase
{
    private readonly IConfigurationProvider _configProvider;
    private readonly SearchCoordinatorService _searchCoordinator;
    private readonly SeasonsCacheService _seasonsCache;
    private readonly IStreamProvider _provider;
    private readonly ILogger<DiscoveryController> _logger;

    public DiscoveryController(
        IConfigurationProvider configProvider,
        SearchCoordinatorService searchCoordinator,
        SeasonsCacheService seasonsCache,
        IStreamProvider provider,
        ILogger<DiscoveryController> logger)
    {
        _configProvider = configProvider;
        _searchCoordinator = searchCoordinator;
        _seasonsCache = seasonsCache;
        _provider = provider;
        _logger = logger;
    }

    [HttpGet("client-config")]
    [Authorize]
    public ActionResult<ClientConfigDto> GetClientConfig()
    {
        var config = _configProvider.Current;
        return Ok(new ClientConfigDto
        {
            EnableSeerrFinModalButton = config.EnableSeerrFinModalButton,
            EnableSearchStreamingRow = config.EnableSearchStreamingRow,
            EnableSidebarStreamingSection = config.EnableSidebarStreamingSection,
            EnableTvSeriesSupport = config.EnableTvSeriesSupport,
            PreferAnimeSubIta = config.PreferAnimeSubIta,
            EnabledSites = config.GetEnabledSites()
        });
    }

    [HttpGet("search")]
    [Authorize]
    public async Task<ActionResult<SearchResponseDto>> Search(
        [FromQuery] string? query,
        [FromQuery] string? site,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2)
        {
            return Ok(new SearchResponseDto { Query = query?.Trim() ?? string.Empty });
        }

        var result = await _searchCoordinator.SearchAsync(query, site, cancellationToken).ConfigureAwait(false);
        return Ok(result);
    }

    [HttpPost("match")]
    [Authorize]
    public async Task<ActionResult<MatchResponseDto>> Match(
        [FromBody] MatchRequestDto? request,
        CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Title))
        {
            return BadRequest(new { error = "Title is required." });
        }

        var match = await _searchCoordinator.MatchAsync(request, cancellationToken).ConfigureAwait(false);
        return Ok(match);
    }

    [HttpPost("seasons")]
    [Authorize]
    public async Task<ActionResult<SeasonsResponseDto>> GetSeasons(
        [FromBody] SeasonsRequestDto? request,
        CancellationToken cancellationToken)
    {
        if (!_configProvider.Current.EnableTvSeriesSupport)
        {
            return StatusCode(403, new { error = "TV series streaming is disabled in DirectStream settings." });
        }

        if (request is null || string.IsNullOrWhiteSpace(request.Site))
        {
            return BadRequest(new { error = "Site and payload are required." });
        }

        try
        {
            var seasons = await _seasonsCache.GetSeasonsAsync(request.Site.Trim(), request.Payload, cancellationToken)
                .ConfigureAwait(false);
            return Ok(new SeasonsResponseDto
            {
                Site = request.Site.Trim(),
                Seasons = seasons
            });
        }
        catch (ProviderException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.ErrorCode });
        }
    }

    [HttpGet("admin/health")]
    [Authorize(Policy = "RequiresElevation")]
    public async Task<ActionResult<ProviderHealthDto>> GetHealth(CancellationToken cancellationToken)
    {
        if (!FileTransformationRegistrar.IsRegistered)
        {
            FileTransformationRegistrar.TryRegister(_logger);
        }

        var health = await _provider.CheckHealthAsync(cancellationToken).ConfigureAwait(false);
        health.UiRegistered = FileTransformationRegistrar.IsRegistered;
        health.UiStatus = FileTransformationRegistrar.LastStatus;
        return Ok(health);
    }

    [HttpPost("admin/health")]
    [Authorize(Policy = "RequiresElevation")]
    public async Task<ActionResult<ProviderHealthDto>> TestHealth(
        [FromBody] HealthCheckOverrideDto? request,
        CancellationToken cancellationToken)
    {
        if (!FileTransformationRegistrar.IsRegistered)
        {
            FileTransformationRegistrar.TryRegister(_logger);
        }

        var health = await _provider.CheckHealthAsync(request?.BaseUrl, request?.ApiKey, cancellationToken)
            .ConfigureAwait(false);
        health.UiRegistered = FileTransformationRegistrar.IsRegistered;
        health.UiStatus = FileTransformationRegistrar.LastStatus;
        return Ok(health);
    }
}
