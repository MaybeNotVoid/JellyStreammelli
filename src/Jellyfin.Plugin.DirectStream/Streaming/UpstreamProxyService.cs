using System.Net;
using System.Text;
using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DirectStream.Streaming;

/// <summary>
/// Constant-memory HTTP reverse proxy for HLS playlists, encryption keys, subtitles, and media segments.
/// Features:
/// - ResponseHeadersRead + Stream.CopyToAsync (no full segment buffering in RAM)
/// - Manual redirect validation with SsrfGuard at every hop
/// - Concurrency bulkhead via SemaphoreSlim
/// - Automatic HLS manifest rewriting for child playlists
/// </summary>
public sealed class UpstreamProxyService
{
    private const int CopyBufferSize = 81920;
    private const int MaxRedirects = 5;
    private const int MaxPlaylistBytes = 4 * 1024 * 1024;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfigurationProvider _configProvider;
    private readonly HlsManifestRewriter _manifestRewriter;
    private readonly ILogger<UpstreamProxyService> _logger;
    private readonly SemaphoreSlim _streamBulkhead;
    private readonly bool _allowLoopbackForTests;

    public UpstreamProxyService(
        IHttpClientFactory httpClientFactory,
        IConfigurationProvider configProvider,
        HlsManifestRewriter manifestRewriter,
        ILogger<UpstreamProxyService> logger,
        bool allowLoopbackForTests = false)
    {
        _httpClientFactory = httpClientFactory;
        _configProvider = configProvider;
        _manifestRewriter = manifestRewriter;
        _logger = logger;
        _allowLoopbackForTests = allowLoopbackForTests;
        _streamBulkhead = new SemaphoreSlim(Math.Clamp(configProvider.Current.MaxConcurrentStreams, 1, 32));
    }

    public async Task ProxyAsync(
        HttpContext httpContext,
        StreamSession session,
        Uri targetUri,
        string proxyAssetEndpointPath,
        CancellationToken cancellationToken)
    {
        if (!SsrfGuard.IsSafePublicHttpUri(targetUri, _allowLoopbackForTests))
        {
            httpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var acquired = false;
        try
        {
            acquired = await _streamBulkhead.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
            if (!acquired)
            {
                httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                return;
            }

            var timeoutSeconds = _configProvider.Current.ProxyRequestTimeoutSeconds;
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

            var (response, finalUri) = await FetchFollowingSafeRedirectsAsync(
                session,
                targetUri,
                httpContext.Request.Headers.Range.ToString(),
                timeoutCts.Token).ConfigureAwait(false);

            if (response is null)
            {
                httpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            using (response)
            {
                var contentType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
                if (response.IsSuccessStatusCode && IsHlsPlaylist(finalUri, contentType))
                {
                    await WriteRewrittenPlaylistAsync(
                        httpContext,
                        response,
                        finalUri,
                        session,
                        proxyAssetEndpointPath,
                        timeoutCts.Token).ConfigureAwait(false);
                    return;
                }

                await StreamBinaryResponseAsync(httpContext, response, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Client aborted playback/seek — exit quietly without error noise.
        }
        catch (OperationCanceledException)
        {
            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.StatusCode = StatusCodes.Status504GatewayTimeout;
            }
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("DirectStream upstream proxy error for {Host}: {Message}", targetUri.Host, ex.Message);
            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
            }
        }
        finally
        {
            if (acquired)
            {
                _streamBulkhead.Release();
            }
        }
    }

    public async Task WriteMasterPlaylistAsync(
        HttpContext httpContext,
        StreamSession session,
        string proxyAssetEndpointPath,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(session.MasterUrl, UriKind.Absolute, out var masterUri))
        {
            httpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
            return;
        }

        if (!string.IsNullOrWhiteSpace(session.InitialManifestContent) && session.Kind == "hls")
        {
            var tokenTtl = TimeSpan.FromMinutes(_configProvider.Current.SessionIdleTimeoutMinutes + 15);
            var rewritten = _manifestRewriter.Rewrite(
                session.InitialManifestContent,
                masterUri,
                session.SessionId,
                proxyAssetEndpointPath,
                tokenTtl);

            httpContext.Response.StatusCode = StatusCodes.Status200OK;
            httpContext.Response.ContentType = "application/vnd.apple.mpegurl; charset=utf-8";
            httpContext.Response.Headers.CacheControl = "no-store";
            await httpContext.Response.WriteAsync(rewritten, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
            return;
        }

        await ProxyAsync(httpContext, session, masterUri, proxyAssetEndpointPath, cancellationToken).ConfigureAwait(false);
    }

    private async Task<(HttpResponseMessage? Response, Uri FinalUri)> FetchFollowingSafeRedirectsAsync(
        StreamSession session,
        Uri initialUri,
        string? rangeHeader,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(PluginServiceRegistrator.UpstreamProxyHttpClientName);
        var currentUri = initialUri;

        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!SsrfGuard.IsSafePublicHttpUri(currentUri, _allowLoopbackForTests))
            {
                return (null, currentUri);
            }

            using var req = BuildUpstreamRequest(currentUri, session, rangeHeader);
            var response = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            if (IsRedirectStatus(response.StatusCode) && response.Headers.Location is not null && hop < MaxRedirects)
            {
                var nextUri = response.Headers.Location.IsAbsoluteUri
                    ? response.Headers.Location
                    : new Uri(currentUri, response.Headers.Location);
                response.Dispose();
                currentUri = nextUri;
                continue;
            }

            return (response, currentUri);
        }

        return (null, currentUri);
    }

    private async Task WriteRewrittenPlaylistAsync(
        HttpContext httpContext,
        HttpResponseMessage upstreamResponse,
        Uri playlistUri,
        StreamSession session,
        string proxyAssetEndpointPath,
        CancellationToken cancellationToken)
    {
        var contentLength = upstreamResponse.Content.Headers.ContentLength;
        if (contentLength is > MaxPlaylistBytes)
        {
            httpContext.Response.StatusCode = StatusCodes.Status502BadGateway;
            return;
        }

        var rawManifest = await upstreamResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var tokenTtl = TimeSpan.FromMinutes(_configProvider.Current.SessionIdleTimeoutMinutes + 15);
        var rewritten = _manifestRewriter.Rewrite(
            rawManifest,
            playlistUri,
            session.SessionId,
            proxyAssetEndpointPath,
            tokenTtl);

        httpContext.Response.StatusCode = StatusCodes.Status200OK;
        httpContext.Response.ContentType = "application/vnd.apple.mpegurl; charset=utf-8";
        httpContext.Response.Headers.CacheControl = "no-store";
        await httpContext.Response.WriteAsync(rewritten, Encoding.UTF8, cancellationToken).ConfigureAwait(false);
    }

    private static async Task StreamBinaryResponseAsync(
        HttpContext httpContext,
        HttpResponseMessage upstreamResponse,
        CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = (int)upstreamResponse.StatusCode;

        if (upstreamResponse.Content.Headers.ContentType is not null)
        {
            httpContext.Response.ContentType = upstreamResponse.Content.Headers.ContentType.ToString();
        }

        if (upstreamResponse.Content.Headers.ContentLength.HasValue)
        {
            httpContext.Response.ContentLength = upstreamResponse.Content.Headers.ContentLength.Value;
        }

        if (upstreamResponse.Content.Headers.ContentRange is not null)
        {
            httpContext.Response.Headers.ContentRange = upstreamResponse.Content.Headers.ContentRange.ToString();
        }

        if (upstreamResponse.Headers.AcceptRanges.Count > 0)
        {
            httpContext.Response.Headers.AcceptRanges = string.Join(", ", upstreamResponse.Headers.AcceptRanges);
        }

        httpContext.Response.Headers.CacheControl = "private, max-age=60";

        await using var upstreamStream = await upstreamResponse.Content.ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        await upstreamStream.CopyToAsync(httpContext.Response.Body, CopyBufferSize, cancellationToken)
            .ConfigureAwait(false);
    }

    private static HttpRequestMessage BuildUpstreamRequest(Uri uri, StreamSession session, string? rangeHeader)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, uri);

        foreach (var (key, value) in session.Headers)
        {
            if (IsHopByHopHeader(key))
            {
                continue;
            }

            req.Headers.TryAddWithoutValidation(key, value);
        }

        if (session.Cookies.Count > 0 && !req.Headers.Contains("Cookie"))
        {
            var cookieHeader = string.Join("; ", session.Cookies.Select(kv => $"{kv.Key}={kv.Value}"));
            req.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        }

        if (!string.IsNullOrWhiteSpace(rangeHeader))
        {
            req.Headers.TryAddWithoutValidation("Range", rangeHeader);
        }

        return req;
    }

    private static bool IsHlsPlaylist(Uri uri, string contentType)
    {
        if (uri.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase)
            || uri.AbsolutePath.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return contentType.Contains("mpegurl", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsRedirectStatus(HttpStatusCode code) =>
        code is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    private static bool IsHopByHopHeader(string headerName) =>
        headerName.Equals("Host", StringComparison.OrdinalIgnoreCase)
        || headerName.Equals("Connection", StringComparison.OrdinalIgnoreCase)
        || headerName.Equals("Keep-Alive", StringComparison.OrdinalIgnoreCase)
        || headerName.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase)
        || headerName.Equals("Content-Length", StringComparison.OrdinalIgnoreCase);
}
