using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DirectStream.Streaming;

/// <summary>
/// Periodically sweeps idle streaming sessions so memory and remote VibraVid sessions never leak.
/// </summary>
public sealed class SessionCleanupHostedService : BackgroundService
{
    private readonly StreamSessionStore _sessionStore;
    private readonly ILogger<SessionCleanupHostedService> _logger;

    public SessionCleanupHostedService(
        StreamSessionStore sessionStore,
        ILogger<SessionCleanupHostedService> logger)
    {
        _sessionStore = sessionStore;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(2));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                var purged = _sessionStore.PurgeExpired();
                if (purged > 0)
                {
                    _logger.LogInformation("DirectStream: cleaned up {Count} expired streaming session(s).", purged);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }
}
