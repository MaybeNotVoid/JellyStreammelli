using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.DirectStream.Streaming;

/// <summary>
/// RFC 8216 HLS manifest rewriter that turns every media segment, variant playlist,
/// audio/subtitle track URI, init map, and encryption key URI into an HMAC-signed local proxy URL.
/// </summary>
public sealed partial class HlsManifestRewriter
{
    private readonly HmacUrlSigner _signer;

    public HlsManifestRewriter(HmacUrlSigner signer)
    {
        _signer = signer;
    }

    [GeneratedRegex(@"URI=""([^""]+)""", RegexOptions.Compiled)]
    private static partial Regex TagUriAttributeRegex();

    public string Rewrite(
        string manifestContent,
        Uri basePlaylistUri,
        string sessionId,
        string proxyAssetEndpointPath,
        TimeSpan tokenTtl)
    {
        if (string.IsNullOrEmpty(manifestContent))
        {
            return string.Empty;
        }

        var lines = manifestContent.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var sb = new StringBuilder(manifestContent.Length + 1024);

        for (var i = 0; i < lines.Length; i++)
        {
            var rawLine = lines[i];
            var trimmed = rawLine.Trim();

            if (string.IsNullOrEmpty(trimmed))
            {
                sb.AppendLine();
                continue;
            }

            if (trimmed.StartsWith('#'))
            {
                var rewrittenTag = RewriteTagAttributes(trimmed, basePlaylistUri, sessionId, proxyAssetEndpointPath, tokenTtl);
                sb.AppendLine(rewrittenTag);
                continue;
            }

            var proxied = ToProxiedUrl(trimmed, basePlaylistUri, sessionId, proxyAssetEndpointPath, tokenTtl);
            sb.AppendLine(proxied);
        }

        return sb.ToString();
    }

    private string RewriteTagAttributes(
        string tagLine,
        Uri basePlaylistUri,
        string sessionId,
        string proxyAssetEndpointPath,
        TimeSpan tokenTtl)
    {
        if (!tagLine.Contains("URI=\"", StringComparison.Ordinal))
        {
            return tagLine;
        }

        return TagUriAttributeRegex().Replace(tagLine, match =>
        {
            var rawUri = match.Groups[1].Value;
            var proxied = ToProxiedUrl(rawUri, basePlaylistUri, sessionId, proxyAssetEndpointPath, tokenTtl);
            return $"URI=\"{proxied}\"";
        });
    }

    private string ToProxiedUrl(
        string rawReference,
        Uri basePlaylistUri,
        string sessionId,
        string proxyAssetEndpointPath,
        TimeSpan tokenTtl)
    {
        if (!Uri.TryCreate(basePlaylistUri, rawReference, out var resolved))
        {
            return rawReference;
        }

        var token = _signer.SignUrl(sessionId, resolved.AbsoluteUri, tokenTtl);
        return $"{proxyAssetEndpointPath}?t={Uri.EscapeDataString(token)}";
    }
}
