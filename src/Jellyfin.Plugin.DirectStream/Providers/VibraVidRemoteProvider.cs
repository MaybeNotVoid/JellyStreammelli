using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Resilience;
using Jellyfin.Plugin.DirectStream.Services;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DirectStream.Providers;

/// <summary>
/// HTTP client implementation targeting VibraVid's built-in Remote API (/api/remote/*).
/// </summary>
public sealed class VibraVidRemoteProvider : IStreamProvider
{
    private const string KeyHeaderName = "X-VibraVid-Key";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfigurationProvider _configProvider;
    private readonly CircuitBreaker _circuitBreaker;
    private readonly ILogger<VibraVidRemoteProvider> _logger;

    public VibraVidRemoteProvider(
        IHttpClientFactory httpClientFactory,
        IConfigurationProvider configProvider,
        CircuitBreaker circuitBreaker,
        ILogger<VibraVidRemoteProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configProvider = configProvider;
        _circuitBreaker = circuitBreaker;
        _logger = logger;
    }

    public Task<ProviderHealthDto> CheckHealthAsync(CancellationToken cancellationToken) =>
        CheckHealthAsync(null, null, cancellationToken);

    public async Task<ProviderHealthDto> CheckHealthAsync(
        string? baseUrlOverride,
        string? apiKeyOverride,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        var baseUrl = string.IsNullOrWhiteSpace(baseUrlOverride)
            ? config.VibraVidBaseUrl
            : baseUrlOverride.Trim().TrimEnd('/');
        var apiKey = apiKeyOverride is null ? config.VibraVidApiKey : apiKeyOverride.Trim();

        var dto = new ProviderHealthDto
        {
            BaseUrl = baseUrl,
            CircuitState = _circuitBreaker.CurrentState.ToString()
        };

        try
        {
            using var timeoutCts = CreateTimeoutCts(config.SearchTimeoutSeconds, cancellationToken);
            using var healthResponse = await SendRawAsync(
                    HttpMethod.Get,
                    "/api/remote/health/",
                    null,
                    timeoutCts.Token,
                    baseUrl,
                    apiKey)
                .ConfigureAwait(false);

            if (!healthResponse.IsSuccessStatusCode)
            {
                dto.Error = $"VibraVid health endpoint ha risposto HTTP {(int)healthResponse.StatusCode} ({baseUrl}).";
                return dto;
            }

            var sites = await GetAvailableSitesInternalAsync(timeoutCts.Token, baseUrl, apiKey).ConfigureAwait(false);
            _circuitBreaker.RecordSuccess();
            dto.Healthy = true;
            dto.CircuitState = _circuitBreaker.CurrentState.ToString();
            dto.AvailableSites = sites;
            return dto;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            dto.Error = $"Timeout dopo {config.SearchTimeoutSeconds}s verso {baseUrl} (controlla firewall porta 8786 e host 0.0.0.0 su VibraVid).";
            return dto;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            dto.Error = $"{ex.Message} ({baseUrl})";
            return dto;
        }
    }

    public Task<IReadOnlyList<string>> GetAvailableSitesAsync(CancellationToken cancellationToken)
    {
        var timeout = _configProvider.Current.SearchTimeoutSeconds;
        return ExecuteProtectedAsync(timeout, ct => GetAvailableSitesInternalAsync(ct), cancellationToken);
    }

    public Task<IReadOnlyList<SearchResultItem>> SearchAsync(string site, string query, CancellationToken cancellationToken)
    {
        var timeout = _configProvider.Current.SearchTimeoutSeconds;
        return ExecuteProtectedAsync(timeout, async ct =>
        {
            var body = new { site, query };
            using var doc = await PostJsonAsync("/api/remote/search/", body, ct).ConfigureAwait(false);
            var list = new List<SearchResultItem>();

            if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            {
                return (IReadOnlyList<SearchResultItem>)list;
            }

            foreach (var row in results.EnumerateArray())
            {
                var item = ParseSearchRow(row, site);
                if (item is not null)
                {
                    list.Add(item);
                }
            }

            return (IReadOnlyList<SearchResultItem>)list;
        }, cancellationToken);
    }

    public Task<IReadOnlyList<SeasonItemDto>> GetSeasonsAsync(string site, JsonElement payload, CancellationToken cancellationToken)
    {
        // Long-running TV series (e.g., 25+ seasons) can take 30-75s on upstream scrapers.
        // Do not trip the global circuit breaker on slow season scrapes.
        var timeout = Math.Clamp(Math.Max(90, _configProvider.Current.ResolveTimeoutSeconds * 2), 60, 150);
        return ExecuteProtectedAsync(timeout, async ct =>
        {
            var body = new { site, payload };
            using var doc = await PostJsonAsync("/api/remote/seasons/", body, ct).ConfigureAwait(false);
            var seasons = new List<SeasonItemDto>();

            if (!doc.RootElement.TryGetProperty("seasons", out var arr) || arr.ValueKind != JsonValueKind.Array)
            {
                return (IReadOnlyList<SeasonItemDto>)seasons;
            }

            foreach (var s in arr.EnumerateArray())
            {
                var seasonNum = ReadInt(s, "number");
                var seasonName = ReadString(s, "name") ?? $"Stagione {seasonNum}";
                var episodes = new List<EpisodeItemDto>();

                if (s.TryGetProperty("episodes", out var epArr) && epArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var ep in epArr.EnumerateArray())
                    {
                        var epNum = ReadInt(ep, "number");
                        var epName = ReadString(ep, "name") ?? $"Episodio {epNum}";
                        episodes.Add(new EpisodeItemDto { Number = epNum, Name = epName });
                    }
                }

                seasons.Add(new SeasonItemDto
                {
                    Number = seasonNum,
                    Name = seasonName,
                    Episodes = episodes
                });
            }

            return (IReadOnlyList<SeasonItemDto>)seasons;
        }, cancellationToken, affectCircuitBreaker: false);
    }

    public Task<ResolvedStreamResult> ResolveAsync(
        string site,
        JsonElement payload,
        int? season,
        int? episode,
        CancellationToken cancellationToken)
    {
        var timeout = _configProvider.Current.ResolveTimeoutSeconds;
        return ExecuteProtectedAsync(timeout, async ct =>
        {
            var reqObj = new Dictionary<string, object?>
            {
                ["site"] = site,
                ["payload"] = payload
            };

            if (season.HasValue && season.Value > 0)
            {
                reqObj["season"] = season.Value.ToString();
            }

            if (episode.HasValue && episode.Value > 0)
            {
                reqObj["episodes"] = episode.Value.ToString();
            }

            using var doc = await PostJsonAsync("/api/remote/resolve/", reqObj, ct).ConfigureAwait(false);
            var root = doc.RootElement;
            var remoteSessionId = ReadString(root, "session_id") ?? string.Empty;

            if (!root.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array || items.GetArrayLength() == 0)
            {
                throw new ProviderException("VibraVid did not return any playable media items.", 404, "no_media_resolved");
            }

            var first = items[0];
            var result = ParseResolvedItem(first, remoteSessionId);
            if (string.IsNullOrWhiteSpace(result.Url))
            {
                throw new ProviderException("Resolved stream URL is empty.", 502, "empty_stream_url");
            }

            return result;
        }, cancellationToken);
    }

    public async Task CloseRemoteSessionAsync(string remoteSessionId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(remoteSessionId))
        {
            return;
        }

        try
        {
            using var cts = CreateTimeoutCts(5, cancellationToken);
            using var resp = await SendRawAsync(
                HttpMethod.Delete,
                $"/api/remote/session/{Uri.EscapeDataString(remoteSessionId)}/",
                null,
                cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "DirectStream: best-effort close of remote session {SessionId} failed.", remoteSessionId);
        }
    }

    private async Task<IReadOnlyList<string>> GetAvailableSitesInternalAsync(
        CancellationToken cancellationToken,
        string? baseUrlOverride = null,
        string? apiKeyOverride = null)
    {
        using var resp = await SendRawAsync(
                HttpMethod.Get,
                "/api/remote/sites/",
                null,
                cancellationToken,
                baseUrlOverride,
                apiKeyOverride)
            .ConfigureAwait(false);
        using var doc = await ParseResponseOrThrowAsync(resp, cancellationToken).ConfigureAwait(false);
        var list = new List<string>();
        if (doc.RootElement.TryGetProperty("sites", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                var name = item.GetString();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    list.Add(name.Trim());
                }
            }
        }

        return list;
    }

    private async Task<T> ExecuteProtectedAsync<T>(
        int timeoutSeconds,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken,
        bool affectCircuitBreaker = true)
    {
        if (affectCircuitBreaker && !_circuitBreaker.TryAcquireExecution(out var reason))
        {
            throw new ProviderException(reason ?? "VibraVid service temporarily unavailable.", 503, "circuit_open");
        }

        using var timeoutCts = CreateTimeoutCts(timeoutSeconds, cancellationToken);
        try
        {
            var result = await operation(timeoutCts.Token).ConfigureAwait(false);
            if (affectCircuitBreaker)
            {
                _circuitBreaker.RecordSuccess();
            }

            return result;
        }
        catch (ProviderException ex)
        {
            if (affectCircuitBreaker)
            {
                if (ex.StatusCode >= 500)
                {
                    _circuitBreaker.RecordFailure();
                }
                else
                {
                    _circuitBreaker.RecordSuccess();
                }
            }

            throw;
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            if (affectCircuitBreaker)
            {
                _circuitBreaker.RecordFailure();
            }

            throw new ProviderException($"VibraVid request timed out after {timeoutSeconds}s.", 504, "provider_timeout", ex);
        }
        catch (HttpRequestException ex)
        {
            if (affectCircuitBreaker)
            {
                _circuitBreaker.RecordFailure();
            }

            throw new ProviderException($"Cannot reach VibraVid at {_configProvider.Current.VibraVidBaseUrl}: {ex.Message}", 502, "provider_unreachable", ex);
        }
    }

    private async Task<JsonDocument> PostJsonAsync(string relativePath, object payload, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var resp = await SendRawAsync(HttpMethod.Post, relativePath, content, cancellationToken).ConfigureAwait(false);
        return await ParseResponseOrThrowAsync(resp, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendRawAsync(
        HttpMethod method,
        string relativePath,
        HttpContent? content,
        CancellationToken cancellationToken,
        string? baseUrlOverride = null,
        string? apiKeyOverride = null)
    {
        var config = _configProvider.Current;
        var baseUrl = (string.IsNullOrWhiteSpace(baseUrlOverride) ? config.VibraVidBaseUrl : baseUrlOverride).TrimEnd('/');
        var apiKey = apiKeyOverride ?? config.VibraVidApiKey;
        if (!Uri.TryCreate($"{baseUrl}{relativePath}", UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ProviderException("Invalid VibraVid Base URL in plugin configuration.", 500, "invalid_config");
        }

        using var request = new HttpRequestMessage(method, uri) { Content = content };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.TryAddWithoutValidation(KeyHeaderName, apiKey);
        }

        var client = _httpClientFactory.CreateClient(PluginServiceRegistrator.VibraVidHttpClientName);
        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<JsonDocument> ParseResponseOrThrowAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var rawBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var errMsg = ExtractErrorMessage(rawBody) ?? $"VibraVid returned HTTP {(int)response.StatusCode}.";
            var code = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "invalid_api_key",
                HttpStatusCode.Forbidden => "site_not_allowed",
                HttpStatusCode.NotFound => "not_found",
                HttpStatusCode.UnprocessableEntity => "unprocessable",
                HttpStatusCode.GatewayTimeout => "provider_timeout",
                _ => "provider_http_error"
            };
            throw new ProviderException(errMsg, (int)response.StatusCode, code);
        }

        try
        {
            return JsonDocument.Parse(string.IsNullOrWhiteSpace(rawBody) ? "{}" : rawBody);
        }
        catch (JsonException ex)
        {
            throw new ProviderException("VibraVid returned invalid JSON.", 502, "invalid_json", ex);
        }
    }

    private static SearchResultItem? ParseSearchRow(JsonElement row, string fallbackSite)
    {
        var title = ReadString(row, "title");
        var hasPayload = row.TryGetProperty("payload", out var payload) && payload.ValueKind == JsonValueKind.Object;
        if (string.IsNullOrWhiteSpace(title) && hasPayload)
        {
            title = ReadString(payload, "name");
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var isMovie = ReadBool(row, "is_movie", defaultValue: true);
        var rawType = ReadString(row, "type") ?? (hasPayload ? ReadString(payload, "type") : null);
        if (!string.IsNullOrWhiteSpace(rawType))
        {
            var lowered = rawType.ToLowerInvariant();
            if (lowered.Contains("tv") || lowered.Contains("serie") || lowered.Contains("anime") && !lowered.Contains("movie"))
            {
                isMovie = false;
            }
            else if (lowered.Contains("film") || lowered.Contains("movie"))
            {
                isMovie = true;
            }
        }

        var site = ReadString(row, "site") ?? fallbackSite;
        var id = hasPayload ? (ReadScalarAsString(payload, "id") ?? ReadString(payload, "slug")) : null;
        var tmdbId = hasPayload ? ReadScalarAsString(payload, "tmdb_id") : null;
        var poster = hasPayload ? (ReadString(payload, "poster") ?? ReadString(payload, "image")) : null;
        var year = ReadScalarAsString(row, "year") ?? (hasPayload ? ReadScalarAsString(payload, "year") : null);
        var lang = hasPayload ? ReadString(payload, "provider_language") : null;
        var slug = hasPayload ? (ReadString(payload, "slug") ?? string.Empty) : string.Empty;

        var (isAnime, isDub, audioLabel) = DetectAnimeAndAudio(site, title, slug, rawType, hasPayload ? payload : null);

        return new SearchResultItem
        {
            Id = string.IsNullOrWhiteSpace(id) ? $"{site}:{title}:{year}" : id,
            Site = site,
            Title = title.Trim(),
            Year = NormalizeYear(year),
            IsMovie = isMovie,
            MediaType = isMovie ? "movie" : "tv",
            TmdbId = tmdbId,
            PosterUrl = poster,
            Language = lang,
            IsAnime = isAnime,
            IsDub = isDub,
            AudioLabel = audioLabel,
            Payload = hasPayload ? payload.Clone() : JsonDocument.Parse("{}").RootElement.Clone()
        };
    }

    private static (bool IsAnime, bool IsDub, string? AudioLabel) DetectAnimeAndAudio(
        string site,
        string title,
        string slug,
        string? rawType,
        JsonElement? payload)
    {
        var siteLower = (site ?? string.Empty).Trim().ToLowerInvariant();
        var typeLower = (rawType ?? string.Empty).Trim().ToLowerInvariant();
        var titleLower = (title ?? string.Empty).Trim().ToLowerInvariant();
        var slugLower = (slug ?? string.Empty).Trim().ToLowerInvariant();

        var isAnimeSite = siteLower.Contains("anime") || siteLower is "crunchyroll";
        var hasAnimeExternalIds = payload.HasValue
            && (!string.IsNullOrWhiteSpace(ReadScalarAsString(payload.Value, "mal_id"))
                || !string.IsNullOrWhiteSpace(ReadScalarAsString(payload.Value, "anilist_id")));
        var isAnimeType = typeLower.Contains("anime") || typeLower is "ova" or "ona" or "tv short";
        var isAnime = isAnimeSite || hasAnimeExternalIds || isAnimeType;

        var dubFromPayload = payload.HasValue
            && (ReadTruthyFlag(payload.Value, "DUB") || ReadTruthyFlag(payload.Value, "dub"));

        var hasExplicitSubIta = titleLower.Contains("sub ita")
            || titleLower.Contains("sub-ita")
            || titleLower.Contains("subita")
            || slugLower.EndsWith("-sub-ita", StringComparison.Ordinal);

        var hasExplicitItaDub = !hasExplicitSubIta
            && (titleLower.Contains("(ita)")
                || titleLower.Contains("[ita]")
                || titleLower.Contains("dub ita")
                || titleLower.Contains("ita dub")
                || titleLower.EndsWith(" ita", StringComparison.Ordinal)
                || slugLower.EndsWith("-ita", StringComparison.Ordinal));

        var isDub = !hasExplicitSubIta && (dubFromPayload || hasExplicitItaDub);

        string? audioLabel = null;
        if (isAnime)
        {
            audioLabel = isDub ? "ITA" : "SUB ITA";
        }
        else if (hasExplicitSubIta)
        {
            audioLabel = "SUB ITA";
        }
        else if (isDub)
        {
            audioLabel = "ITA";
        }

        return (isAnime, isDub, audioLabel);
    }

    private static bool ReadTruthyFlag(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var prop))
        {
            return false;
        }

        return prop.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.Number => prop.TryGetInt32(out var n) && n != 0,
            JsonValueKind.String => prop.GetString() is "1" or "true" or "True" or "yes",
            _ => false
        };
    }

    private static ResolvedStreamResult ParseResolvedItem(JsonElement item, string remoteSessionId)
    {
        var kind = (ReadString(item, "kind") ?? "hls").ToLowerInvariant();
        var mediaTypeRaw = (ReadString(item, "media_type") ?? "Film").ToLowerInvariant();
        var mediaType = mediaTypeRaw.Contains("serie") || mediaTypeRaw.Contains("tv") ? "tv" : "movie";

        return new ResolvedStreamResult
        {
            RemoteSessionId = remoteSessionId,
            Kind = kind,
            Url = ReadString(item, "url") ?? string.Empty,
            ManifestContent = UnpackVibraVidText(item, "manifest_content"),
            Headers = ReadStringMap(item, "headers"),
            Cookies = ReadStringMap(item, "cookies"),
            HasDrm = ReadBool(item, "has_drm", false),
            Title = ReadString(item, "title") ?? "DirectStream",
            Year = NormalizeYear(ReadScalarAsString(item, "year")),
            MediaType = mediaType,
            Season = ReadInt(item, "season"),
            Episode = ReadInt(item, "episode"),
            EpisodeName = ReadString(item, "episode_name"),
            PosterUrl = ReadString(item, "poster_url")
        };
    }

    /// <summary>
    /// Decodes VibraVid's pack_text wire format: null, plain string, or {"z": bool, "d": string}.
    /// </summary>
    internal static string? UnpackVibraVidText(JsonElement parent, string propertyName)
    {
        if (!parent.TryGetProperty(propertyName, out var prop) || prop.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (prop.ValueKind == JsonValueKind.String)
        {
            return prop.GetString();
        }

        if (prop.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var data = ReadString(prop, "d");
        if (data is null)
        {
            return null;
        }

        var compressed = ReadBool(prop, "z", false);
        if (!compressed)
        {
            return data;
        }

        var bytes = Convert.FromBase64String(data);
        using var input = new MemoryStream(bytes);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var reader = new StreamReader(zlib, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static Dictionary<string, string> ReadStringMap(JsonElement parent, string propertyName)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!parent.TryGetProperty(propertyName, out var obj) || obj.ValueKind != JsonValueKind.Object)
        {
            return map;
        }

        foreach (var prop in obj.EnumerateObject())
        {
            var val = prop.Value.ValueKind == JsonValueKind.String
                ? prop.Value.GetString()
                : prop.Value.ToString();
            if (!string.IsNullOrWhiteSpace(prop.Name) && val is not null)
            {
                map[prop.Name] = val;
            }
        }

        return map;
    }

    private static string? ExtractErrorMessage(string rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            return ReadString(doc.RootElement, "error") ?? ReadString(doc.RootElement, "message");
        }
        catch (JsonException)
        {
            return rawBody.Length > 200 ? rawBody[..200] : rawBody;
        }
    }

    private static CancellationTokenSource CreateTimeoutCts(int timeoutSeconds, CancellationToken outer)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
        cts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 2, 180)));
        return cts;
    }

    private static string? ReadString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;

    private static string? ReadScalarAsString(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var prop))
        {
            return null;
        }

        return prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString(),
            JsonValueKind.Number => prop.GetRawText(),
            _ => null
        };
    }

    private static int ReadInt(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var prop))
        {
            return 0;
        }

        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var num))
        {
            return num;
        }

        if (prop.ValueKind == JsonValueKind.String && int.TryParse(prop.GetString(), out var parsed))
        {
            return parsed;
        }

        return 0;
    }

    private static bool ReadBool(JsonElement el, string name, bool defaultValue)
    {
        if (!el.TryGetProperty(name, out var prop))
        {
            return defaultValue;
        }

        return prop.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => defaultValue
        };
    }

    private static string? NormalizeYear(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        return trimmed.Length >= 4 && int.TryParse(trimmed[..4], out var y) && y is >= 1900 and <= 2100
            ? trimmed[..4]
            : null;
    }
}
