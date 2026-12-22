using Jellyfin.Plugin.DirectStream.Models;

namespace Jellyfin.Plugin.DirectStream.Startup;

/// <summary>
/// Pure, idempotent HTML patcher invoked by File Transformation for Jellyfin Web's index.html.
/// </summary>
public static class IndexHtmlPatcher
{
    public const string MarkerAttribute = "data-directstream-injected=\"true\"";

    public static string PatchIndexHtml(PatchRequestPayload payload)
    {
        var html = payload.Contents ?? string.Empty;
        var config = DirectStreamPlugin.Instance?.Configuration;
        var version = DirectStreamPlugin.Instance?.GetType().Assembly.GetName().Version?.ToString() ?? "1.0.0.0";
        var cacheBust = config?.DeveloperMode == true
            ? $"v={version}&t={DateTimeOffset.UtcNow.Ticks}"
            : $"v={version}&c={config?.CacheBustCounter ?? 0}";

        return ApplyPatch(html, cacheBust);
    }

    public static string ApplyPatch(string html, string cacheQuery)
    {
        if (string.IsNullOrEmpty(html) || html.Contains(MarkerAttribute, StringComparison.Ordinal))
        {
            return html;
        }

        var cssBlock =
            $"<link rel=\"stylesheet\" {MarkerAttribute} href=\"../DirectStream/assets/directstream-player.css?{cacheQuery}\" />"
            + $"<link rel=\"stylesheet\" href=\"../DirectStream/assets/directstream-cast.css?{cacheQuery}\" />"
            + $"<link rel=\"stylesheet\" href=\"../DirectStream/assets/directstream-episode-picker.css?{cacheQuery}\" />"
            + $"<link rel=\"stylesheet\" href=\"../DirectStream/assets/directstream-search.css?{cacheQuery}\" />"
            + $"<link rel=\"stylesheet\" href=\"../DirectStream/assets/directstream-hub.css?{cacheQuery}\" />";

        var scriptBlock =
            $"<script defer src=\"../DirectStream/assets/hls.min.js?{cacheQuery}\"></script>"
            + $"<script defer src=\"../DirectStream/assets/directstream-api.js?{cacheQuery}\"></script>"
            + $"<script defer src=\"../DirectStream/assets/directstream-cast.js?{cacheQuery}\"></script>"
            + $"<script defer src=\"../DirectStream/assets/directstream-player-controls.js?{cacheQuery}\"></script>"
            + $"<script defer src=\"../DirectStream/assets/directstream-player.js?{cacheQuery}\"></script>"
            + $"<script defer src=\"../DirectStream/assets/directstream-episode-picker.js?{cacheQuery}\"></script>"
            + $"<script defer src=\"../DirectStream/assets/directstream-hub.js?{cacheQuery}\"></script>"
            + $"<script defer src=\"../DirectStream/assets/directstream-search-row.js?{cacheQuery}\"></script>"
            + $"<script defer src=\"../DirectStream/assets/directstream-seerrfin-bridge.js?{cacheQuery}\"></script>"
            + $"<script defer src=\"../DirectStream/assets/directstream-boot.js?{cacheQuery}\"></script>";

        var updated = html;
        var headCloseIndex = updated.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        if (headCloseIndex >= 0)
        {
            updated = updated.Insert(headCloseIndex, cssBlock);
        }

        var bodyCloseIndex = updated.IndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        if (bodyCloseIndex >= 0)
        {
            updated = updated.Insert(bodyCloseIndex, scriptBlock);
        }

        return updated;
    }
}
