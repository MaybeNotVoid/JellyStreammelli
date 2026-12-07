using Jellyfin.Plugin.DirectStream.Channels;
using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Streaming;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DirectStream.Services;

/// <summary>
/// Discovers active remote-controllable Jellyfin sessions (TVs, Android TV, Desktop, Web)
/// and dispatches native Play commands referencing DirectStream's virtual channel item.
/// </summary>
public sealed class RemoteCastService
{
    private const string MasterSentinelTarget = "__directstream_master__";

    private readonly ISessionManager _sessionManager;
    private readonly IChannelManager _channelManager;
    private readonly IUserManager _userManager;
    private readonly IConfigurationProvider _configProvider;
    private readonly HmacUrlSigner _signer;
    private readonly ILogger<RemoteCastService> _logger;

    public RemoteCastService(
        ISessionManager sessionManager,
        IChannelManager channelManager,
        IUserManager userManager,
        IConfigurationProvider configProvider,
        HmacUrlSigner signer,
        ILogger<RemoteCastService> logger)
    {
        _sessionManager = sessionManager;
        _channelManager = channelManager;
        _userManager = userManager;
        _configProvider = configProvider;
        _signer = signer;
        _logger = logger;
    }

    public IReadOnlyList<RemoteSessionDto> GetControllableSessions(Guid userId)
    {
        var results = new List<RemoteSessionDto>();

        foreach (var session in _sessionManager.Sessions)
        {
            if (session is null || !session.SupportsRemoteControl)
            {
                continue;
            }

            if (userId != Guid.Empty && session.UserId != Guid.Empty && session.UserId != userId)
            {
                continue;
            }

            results.Add(new RemoteSessionDto
            {
                Id = session.Id,
                DeviceName = string.IsNullOrWhiteSpace(session.DeviceName) ? "Dispositivo Jellyfin" : session.DeviceName,
                Client = string.IsNullOrWhiteSpace(session.Client) ? "Jellyfin" : session.Client,
                UserName = session.UserName ?? string.Empty,
                IsPlaying = session.NowPlayingItem is not null,
                NowPlayingTitle = session.NowPlayingItem?.Name
            });
        }

        return results;
    }

    public async Task<CastPlayResponseDto> PrepareAndCastAsync(
        StreamSession streamSession,
        string? targetJellyfinSessionId,
        string? title,
        string? posterUrl,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var tokenTtl = TimeSpan.FromMinutes(_configProvider.Current.SessionIdleTimeoutMinutes + 15);
        var masterToken = _signer.SignUrl(streamSession.SessionId, MasterSentinelTarget, tokenTtl);

        DirectStreamChannel.SetActiveSlot(
            streamSession.SessionId,
            masterToken,
            streamSession.Kind,
            title ?? "DirectStream",
            posterUrl);

        var channelItem = await ResolveActiveChannelItemAsync(userId, cancellationToken).ConfigureAwait(false);
        if (channelItem is null)
        {
            return new CastPlayResponseDto
            {
                Success = false,
                Message = "Canale virtuale DirectStream non trovato in Jellyfin. Esegui 'Aggiorna canali' nelle Attività Pianificate o riavvia Jellyfin."
            };
        }

        if (string.IsNullOrWhiteSpace(targetJellyfinSessionId))
        {
            return new CastPlayResponseDto
            {
                Success = true,
                JellyfinItemId = channelItem.Id.ToString("N"),
                Message = "Pronto per la riproduzione nel player nativo Jellyfin."
            };
        }

        var controllingSessionId = _sessionManager.Sessions
            .FirstOrDefault(s => s.UserId == userId && !string.Equals(s.Id, targetJellyfinSessionId, StringComparison.Ordinal))?.Id
            ?? targetJellyfinSessionId;

        try
        {
            await _sessionManager.SendPlayCommand(
                controllingSessionId,
                targetJellyfinSessionId,
                new PlayRequest
                {
                    ItemIds = [channelItem.Id],
                    PlayCommand = PlayCommand.PlayNow,
                    ControllingUserId = userId
                },
                cancellationToken).ConfigureAwait(false);

            return new CastPlayResponseDto
            {
                Success = true,
                JellyfinItemId = channelItem.Id.ToString("N"),
                TargetSessionId = targetJellyfinSessionId,
                Message = "Riproduzione avviata sulla sessione Jellyfin selezionata!"
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "DirectStream: failed to send play command to session {SessionId}", targetJellyfinSessionId);
            return new CastPlayResponseDto
            {
                Success = false,
                JellyfinItemId = channelItem.Id.ToString("N"),
                TargetSessionId = targetJellyfinSessionId,
                Message = $"Impossibile inviare il comando alla sessione: {ex.Message}"
            };
        }
    }

    private async Task<BaseItem?> ResolveActiveChannelItemAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = userId != Guid.Empty ? _userManager.GetUserById(userId) : null;
        var dsChannel = await FindDirectStreamChannelAsync(userId).ConfigureAwait(false);

        if (dsChannel is null)
        {
            await TryRefreshChannelsOnDemandAsync(cancellationToken).ConfigureAwait(false);
            dsChannel = await FindDirectStreamChannelAsync(userId).ConfigureAwait(false);
        }

        if (dsChannel is null)
        {
            return null;
        }

        var itemsResult = await _channelManager.GetChannelItemsInternal(
            new InternalItemsQuery(user)
            {
                ChannelIds = [dsChannel.Id],
                Limit = 5
            },
            new Progress<double>(),
            cancellationToken).ConfigureAwait(false);

        return itemsResult.Items.FirstOrDefault();
    }

    private async Task<Channel?> FindDirectStreamChannelAsync(Guid userId)
    {
        var channels = await _channelManager.GetChannelsInternalAsync(
            new ChannelQuery { UserId = userId }).ConfigureAwait(false);

        return channels.Items.FirstOrDefault(
            c => string.Equals(c.Name, DirectStreamChannel.ChannelName, StringComparison.OrdinalIgnoreCase));
    }

    private async Task TryRefreshChannelsOnDemandAsync(CancellationToken cancellationToken)
    {
        try
        {
            var refreshMethod = _channelManager.GetType().GetMethod("RefreshChannels");
            if (refreshMethod?.Invoke(_channelManager, [new Progress<double>(), cancellationToken]) is Task task)
            {
                await task.ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "DirectStream: on-demand RefreshChannels attempt failed.");
        }
    }
}
