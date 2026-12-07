using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Providers;
using Jellyfin.Plugin.DirectStream.Services;
using Jellyfin.Plugin.DirectStream.Streaming;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.DirectStream.Controllers;

/// <summary>
/// Handles stream resolution, authenticated session creation, HMAC-verified HLS/MP4 proxying,
/// and deterministic session teardown.
/// </summary>
[ApiController]
[Route("DirectStream")]
public sealed class PlaybackController : ControllerBase
{
    private const string MasterSentinelTarget = "__directstream_master__";

    private readonly IConfigurationProvider _configProvider;
    private readonly IStreamProvider _provider;
    private readonly StreamSessionStore _sessionStore;
    private readonly HmacUrlSigner _signer;
    private readonly UpstreamProxyService _proxyService;

    public PlaybackController(
        IConfigurationProvider configProvider,
        IStreamProvider provider,
        StreamSessionStore sessionStore,
        HmacUrlSigner signer,
        UpstreamProxyService proxyService)
    {
        _configProvider = configProvider;
        _provider = provider;
        _sessionStore = sessionStore;
        _signer = signer;
        _proxyService = proxyService;
    }

    [HttpPost("resolve")]
    [Authorize]
    public async Task<ActionResult<ResolveResponseDto>> Resolve(
        [FromBody] ResolveRequestDto? request,
        CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Site))
        {
            return BadRequest(new { error = "Site and payload are required." });
        }

        var config = _configProvider.Current;
        var site = request.Site.Trim().ToLowerInvariant();
        if (!config.GetEnabledSites().Contains(site, StringComparer.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = $"Site '{site}' is not enabled." });
        }

        try
        {
            var resolved = await _provider.ResolveAsync(site, request.Payload, request.Season, request.Episode, cancellationToken)
                .ConfigureAwait(false);

            if (resolved.HasDrm)
            {
                await _provider.CloseRemoteSessionAsync(resolved.RemoteSessionId, CancellationToken.None)
                    .ConfigureAwait(false);
                return UnprocessableEntity(new
                {
                    code = "drm_not_supported",
                    error = "Questo contenuto è protetto da DRM e non può essere riprodotto in streaming diretto dal browser."
                });
            }

            if (resolved.Kind is not ("hls" or "mp4"))
            {
                await _provider.CloseRemoteSessionAsync(resolved.RemoteSessionId, CancellationToken.None)
                    .ConfigureAwait(false);
                return UnprocessableEntity(new
                {
                    code = "unsupported_stream_kind",
                    error = $"Formato stream '{resolved.Kind}' non supportato per la riproduzione diretta nel browser."
                });
            }

            var userId = GetCurrentUserId();
            var session = _sessionStore.Create(userId, site, resolved);
            var tokenTtl = TimeSpan.FromMinutes(config.SessionIdleTimeoutMinutes + 15);
            var masterToken = _signer.SignUrl(session.SessionId, MasterSentinelTarget, tokenTtl);

            var endpointName = session.Kind == "mp4" ? "media.mp4" : "master.m3u8";
            var playlistUrl = $"DirectStream/stream/{Uri.EscapeDataString(session.SessionId)}/{endpointName}?t={Uri.EscapeDataString(masterToken)}";

            return Ok(new ResolveResponseDto
            {
                SessionId = session.SessionId,
                PlaylistUrl = playlistUrl,
                Kind = session.Kind,
                Title = resolved.Title,
                Year = resolved.Year,
                MediaType = resolved.MediaType,
                Season = resolved.Season,
                Episode = resolved.Episode,
                EpisodeName = resolved.EpisodeName,
                PosterUrl = resolved.PosterUrl
            });
        }
        catch (ProviderException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message, code = ex.ErrorCode });
        }
    }

    [HttpGet("stream/{sessionId}/master.m3u8")]
    [HttpGet("stream/{sessionId}/media.mp4")]
    [AllowAnonymous]
    public async Task GetMasterStream(
        [FromRoute] string sessionId,
        [FromQuery(Name = "t")] string? token,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token)
            || !_signer.TryVerifyUrl(token, sessionId, out var target)
            || !string.Equals(target, MasterSentinelTarget, StringComparison.Ordinal))
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var session = _sessionStore.TryGetActive(sessionId);
        if (session is null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // Relative "asset" path preserves reverse-proxy prefixes and Jellyfin base URL automatically.
        await _proxyService.WriteMasterPlaylistAsync(HttpContext, session, "asset", cancellationToken)
            .ConfigureAwait(false);
    }

    [HttpGet("stream/{sessionId}/asset")]
    [AllowAnonymous]
    public async Task GetProxiedAsset(
        [FromRoute] string sessionId,
        [FromQuery(Name = "t")] string? token,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token)
            || !_signer.TryVerifyUrl(token, sessionId, out var targetUrl)
            || !Uri.TryCreate(targetUrl, UriKind.Absolute, out var targetUri))
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var session = _sessionStore.TryGetActive(sessionId);
        if (session is null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await _proxyService.ProxyAsync(HttpContext, session, targetUri, "asset", cancellationToken)
            .ConfigureAwait(false);
    }

    [HttpDelete("session/{sessionId}")]
    [Authorize]
    public async Task<ActionResult> CloseSession(
        [FromRoute] string sessionId,
        CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        var removed = await _sessionStore.RemoveForUserAsync(sessionId, userId, cancellationToken)
            .ConfigureAwait(false);

        return removed ? NoContent() : NotFound();
    }

    private Guid GetCurrentUserId()
    {
        var raw = User.Claims.FirstOrDefault(
            c => c.Type.Equals("Jellyfin-UserId", StringComparison.OrdinalIgnoreCase))?.Value;
        return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
    }
}
