namespace Jellyfin.Plugin.DirectStream.Models;

/// <summary>
/// Active streaming proxy session bound to a single Jellyfin user and TTL.
/// </summary>
public sealed class StreamSession
{
    private long _lastAccessedTicks;

    public StreamSession(
        string sessionId,
        Guid userId,
        string site,
        string remoteSessionId,
        string kind,
        string masterUrl,
        string? initialManifestContent,
        IReadOnlyDictionary<string, string> headers,
        IReadOnlyDictionary<string, string> cookies,
        DateTimeOffset createdAt)
    {
        SessionId = sessionId;
        UserId = userId;
        Site = site;
        RemoteSessionId = remoteSessionId;
        Kind = kind;
        MasterUrl = masterUrl;
        InitialManifestContent = initialManifestContent;
        Headers = headers;
        Cookies = cookies;
        CreatedAt = createdAt;
        _lastAccessedTicks = createdAt.UtcTicks;
    }

    public string SessionId { get; }

    public Guid UserId { get; }

    public string Site { get; }

    public string RemoteSessionId { get; }

    public string Kind { get; }

    public string MasterUrl { get; }

    public string? InitialManifestContent { get; }

    public IReadOnlyDictionary<string, string> Headers { get; }

    public IReadOnlyDictionary<string, string> Cookies { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset LastAccessedAt => new(Interlocked.Read(ref _lastAccessedTicks), TimeSpan.Zero);

    public void Touch(DateTimeOffset now)
    {
        Interlocked.Exchange(ref _lastAccessedTicks, now.UtcTicks);
    }
}
