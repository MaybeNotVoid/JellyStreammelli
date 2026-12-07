using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Services;
using Jellyfin.Plugin.DirectStream.Streaming;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.DirectStream.Controllers;

/// <summary>
/// Endpoints for casting active DirectStream sessions to other open Jellyfin sessions (TV, Desktop, etc.)
/// or opening them in Jellyfin's native playbackManager.
/// </summary>
[ApiController]
[Route("DirectStream/cast")]
[Authorize]
public sealed class CastController : ControllerBase
{
    private readonly RemoteCastService _castService;
    private readonly StreamSessionStore _sessionStore;

    public CastController(RemoteCastService castService, StreamSessionStore sessionStore)
    {
        _castService = castService;
        _sessionStore = sessionStore;
    }

    [HttpGet("sessions")]
    public ActionResult<IReadOnlyList<RemoteSessionDto>> GetSessions()
    {
        var userId = GetCurrentUserId();
        return Ok(_castService.GetControllableSessions(userId));
    }

    [HttpPost("play")]
    public async Task<ActionResult<CastPlayResponseDto>> CastPlay(
        [FromBody] CastPlayRequestDto? request,
        CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.StreamSessionId))
        {
            return BadRequest(new { error = "streamSessionId is required." });
        }

        var streamSession = _sessionStore.TryGetActive(request.StreamSessionId);
        if (streamSession is null)
        {
            return NotFound(new { error = "Sessione di streaming scaduta o non trovata." });
        }

        var userId = GetCurrentUserId();
        var result = await _castService.PrepareAndCastAsync(
            streamSession,
            request.TargetJellyfinSessionId,
            request.Title,
            request.PosterUrl,
            userId,
            cancellationToken).ConfigureAwait(false);

        return result.Success ? Ok(result) : StatusCode(422, result);
    }

    private Guid GetCurrentUserId()
    {
        var raw = User.Claims.FirstOrDefault(
            c => c.Type.Equals("Jellyfin-UserId", StringComparison.OrdinalIgnoreCase))?.Value;
        return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
    }
}
