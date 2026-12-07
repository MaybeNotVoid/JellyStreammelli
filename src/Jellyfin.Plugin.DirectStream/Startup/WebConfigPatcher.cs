using System.Text.Json;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.DirectStream.Models;

namespace Jellyfin.Plugin.DirectStream.Startup;

/// <summary>
/// Pure, idempotent patcher for Jellyfin Web's config.json that injects the "Streaming"
/// entry into menuLinks (rendered natively in Jellyfin 12's sidebar drawer and top toolbar).
/// </summary>
public static class WebConfigPatcher
{
    public const string StreamingRouteUrl = "#/directstream";

    public static string PatchWebConfig(PatchRequestPayload payload)
    {
        var contents = payload.Contents ?? string.Empty;
        var enabled = DirectStreamPlugin.Instance?.Configuration.EnableSidebarStreamingSection ?? true;
        return ApplyPatch(contents, enabled);
    }

    public static string ApplyPatch(string contents, bool enableSidebarLink)
    {
        if (string.IsNullOrWhiteSpace(contents))
        {
            return contents;
        }

        JsonObject? root;
        try
        {
            root = JsonNode.Parse(contents) as JsonObject;
        }
        catch (JsonException)
        {
            return contents;
        }

        if (root is null)
        {
            return contents;
        }

        var menuLinks = root["menuLinks"] as JsonArray ?? new JsonArray();

        // Remove any previous DirectStream link so updates remain idempotent
        for (var i = menuLinks.Count - 1; i >= 0; i--)
        {
            var url = menuLinks[i]?["url"]?.GetValue<string>();
            if (string.Equals(url, StreamingRouteUrl, StringComparison.Ordinal))
            {
                menuLinks.RemoveAt(i);
            }
        }

        if (enableSidebarLink)
        {
            menuLinks.Add(new JsonObject
            {
                ["name"] = "Streaming",
                ["icon"] = "play_circle",
                ["url"] = StreamingRouteUrl
            });
        }

        root["menuLinks"] = menuLinks;
        return root.ToJsonString();
    }
}
