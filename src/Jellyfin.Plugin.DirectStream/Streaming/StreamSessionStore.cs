using System.Collections.Concurrent;
using System.Security.Cryptography;
using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Providers;
using Jellyfin.Plugin.DirectStream.Services;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DirectStream.Streaming;

/// <summary>
/// Thread-safe, strictly bounded store for active streaming sessions with TTL expiration
/// and automatic upstream VibraVid session teardown.
/// </summary>
public sealed class StreamSessionStore
{
    private readonly IConfigurationProvider _configProvider;
    private readonly IStreamProvider _provider;
    private readonly ILogger<StreamSessionStore> _logger;
    private readonly Func<DateTimeOffset> _clock;
    private readonly ConcurrentDictionary<string, StreamSession> _sessions = new(StringComparer.Ordinal);

    public StreamSessionStore(
        IConfigurationProvider configProvider,
        IStreamProvider provider,
        ILogger<StreamSessionStore> logger,
        Func<DateTimeOffset>? clock = null)
    {
        _configProvider = configProvider;
        _provider = provider;
        _logger = logger;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public int Count => _sessions.Count;

    public StreamSession Create(Guid userId, string site, ResolvedStreamResult resolved)
    {
        var now = _clock();
        var config = _configProvider.Current;

        PurgeExpiredInternal(now);
        EnforceCapacity(config.MaxActiveSessions);

        var sessionId = GenerateSessionId();
        var session = new StreamSession(
            sessionId: sessionId,
            userId: userId,
            site: site,
            remoteSessionId: resolved.RemoteSessionId,
            kind: resolved.Kind,
            masterUrl: resolved.Url,
            initialManifestContent: resolved.ManifestContent,
            headers: new Dictionary<string, string>(resolved.Headers, StringComparer.OrdinalIgnoreCase),
            cookies: new Dictionary<string, string>(resolved.Cookies, StringComparer.OrdinalIgnoreCase),
            createdAt: now);

        _sessions[sessionId] = session;
        return session;
    }

    public StreamSession? TryGetActive(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || !_sessions.TryGetValue(sessionId, out var session))
        {
            return null;
        }

        var now = _clock();
        var idleTimeout = TimeSpan.FromMinutes(_configProvider.Current.SessionIdleTimeoutMinutes);
        if (now - session.LastAccessedAt > idleTimeout)
        {
            if (_sessions.TryRemove(sessionId, out var expired))
            {
                CloseRemoteInBackground(expired);
            }

            return null;
        }

        session.Touch(now);
        return session;
    }

    public async Task<bool> RemoveForUserAsync(string sessionId, Guid userId, CancellationToken cancellationToken)
    {
        if (!_sessions.TryGetValue(sessionId, out var existing))
        {
            return false;
        }

        if (existing.UserId != userId && userId != Guid.Empty)
        {
            return false;
        }

        if (!_sessions.TryRemove(sessionId, out var removed))
        {
            return false;
        }

        await _provider.CloseRemoteSessionAsync(removed.RemoteSessionId, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public int PurgeExpired()
    {
        return PurgeExpiredInternal(_clock());
    }

    private int PurgeExpiredInternal(DateTimeOffset now)
    {
        var idleTimeout = TimeSpan.FromMinutes(_configProvider.Current.SessionIdleTimeoutMinutes);
        var removedCount = 0;

        foreach (var pair in _sessions)
        {
            if (now - pair.Value.LastAccessedAt > idleTimeout)
            {
                if (_sessions.TryRemove(pair.Key, out var removed))
                {
                    removedCount++;
                    CloseRemoteInBackground(removed);
                }
            }
        }

        return removedCount;
    }

    private void EnforceCapacity(int maxSessions)
    {
        var cap = Math.Max(2, maxSessions);
        if (_sessions.Count < cap)
        {
            return;
        }

        // Evict the least recently accessed session(s)
        var victims = _sessions.Values
            .OrderBy(s => s.LastAccessedAt)
            .Take(_sessions.Count - cap + 1)
            .ToArray();

        foreach (var victim in victims)
        {
            if (_sessions.TryRemove(victim.SessionId, out var removed))
            {
                _logger.LogInformation("DirectStream: evicted idle session {SessionId} due to capacity limit ({Cap}).", removed.SessionId, cap);
                CloseRemoteInBackground(removed);
            }
        }
    }

    private void CloseRemoteInBackground(StreamSession session)
    {
        if (string.IsNullOrWhiteSpace(session.RemoteSessionId))
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await _provider.CloseRemoteSessionAsync(session.RemoteSessionId, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "DirectStream: background remote session cleanup error.");
            }
        });
    }

    private static string GenerateSessionId()
    {
        Span<byte> raw = stackalloc byte[18];
        RandomNumberGenerator.Fill(raw);
        return Convert.ToBase64String(raw)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
