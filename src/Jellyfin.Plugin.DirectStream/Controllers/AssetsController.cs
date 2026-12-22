using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.DirectStream.Controllers;

/// <summary>
/// Serves DirectStream's embedded frontend scripts, stylesheets, and vendored hls.js
/// using a strict static whitelist and versioned ETag caching.
/// </summary>
[ApiController]
[Route("DirectStream/assets")]
[AllowAnonymous]
public sealed class AssetsController : ControllerBase
{
    private static readonly IReadOnlyDictionary<string, (string ResourceSuffix, string ContentType)> AllowedAssets =
        new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
        {
            ["hls.min.js"] = ("Inject.vendor.hls.min.js", "application/javascript; charset=utf-8"),
            ["directstream-api.js"] = ("Inject.directstream-api.js", "application/javascript; charset=utf-8"),
            ["directstream-player.js"] = ("Inject.directstream-player.js", "application/javascript; charset=utf-8"),
            ["directstream-player-controls.js"] = ("Inject.directstream-player-controls.js", "application/javascript; charset=utf-8"),
            ["directstream-player.css"] = ("Inject.directstream-player.css", "text/css; charset=utf-8"),
            ["directstream-cast.js"] = ("Inject.directstream-cast.js", "application/javascript; charset=utf-8"),
            ["directstream-cast.css"] = ("Inject.directstream-cast.css", "text/css; charset=utf-8"),
            ["directstream-episode-picker.js"] = ("Inject.directstream-episode-picker.js", "application/javascript; charset=utf-8"),
            ["directstream-episode-picker.css"] = ("Inject.directstream-episode-picker.css", "text/css; charset=utf-8"),
            ["directstream-hub.js"] = ("Inject.directstream-hub.js", "application/javascript; charset=utf-8"),
            ["directstream-hub.css"] = ("Inject.directstream-hub.css", "text/css; charset=utf-8"),
            ["directstream-search-row.js"] = ("Inject.directstream-search-row.js", "application/javascript; charset=utf-8"),
            ["directstream-search.css"] = ("Inject.directstream-search.css", "text/css; charset=utf-8"),
            ["directstream-seerrfin-bridge.js"] = ("Inject.directstream-seerrfin-bridge.js", "application/javascript; charset=utf-8"),
            ["directstream-boot.js"] = ("Inject.directstream-boot.js", "application/javascript; charset=utf-8"),
            ["banner.png"] = ("Configuration.banner.png", "image/png"),
            ["thumb.png"] = ("Configuration.thumb.png", "image/png")
        };

    [HttpGet("{fileName}")]
    public ActionResult GetAsset([FromRoute] string fileName)
    {
        if (!AllowedAssets.TryGetValue(fileName, out var entry))
        {
            return NotFound();
        }

        var assembly = typeof(DirectStreamPlugin).Assembly;
        var resourceName = $"{typeof(DirectStreamPlugin).Namespace}.{entry.ResourceSuffix}";
        var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            return NotFound();
        }

        ApplyCacheHeaders();
        return File(stream, entry.ContentType);
    }

    private void ApplyCacheHeaders()
    {
        var config = DirectStreamPlugin.Instance?.Configuration;
        var version = typeof(DirectStreamPlugin).Assembly.GetName().Version?.ToString() ?? "1.0.0.0";
        var bust = config?.CacheBustCounter ?? 0;

        Response.Headers.ETag = $"\"ds-v{version}-c{bust}\"";
        Response.Headers.CacheControl = config?.DeveloperMode == true
            ? "no-cache, no-store, must-revalidate"
            : "public, max-age=86400";
    }
}
