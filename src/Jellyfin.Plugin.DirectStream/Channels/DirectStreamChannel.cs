using System.Collections.Concurrent;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;

namespace Jellyfin.Plugin.DirectStream.Channels;

/// <summary>
/// Lightweight virtual Jellyfin Channel exposing the active DirectStream playback slot
/// as a native Jellyfin media item so any Jellyfin client (Android TV, Apple TV, webOS, Tizen,
/// Kodi, or phone-to-TV remote control) can play the proxied stream natively.
/// </summary>
public sealed class DirectStreamChannel : IChannel, IRequiresMediaInfoCallback
{
    public const string ChannelName = "DirectStream";
    public const string ActiveSlotExternalId = "directstream-active-slot";

    private static readonly ConcurrentDictionary<string, ActiveChannelSlot> Slots = new(StringComparer.Ordinal);
    private readonly IServerApplicationHost _applicationHost;

    public DirectStreamChannel(IServerApplicationHost applicationHost)
    {
        _applicationHost = applicationHost;
    }

    public string Name => ChannelName;

    public string Description => "Virtual playback channel for casting DirectStream sessions to Jellyfin TV and remote clients.";

    public string DataVersion => "1.2.0";

    public string HomePageUrl => "https://github.com/MaybeNotVoid/JellyStreammelli";

    public ChannelParentalRating ParentalRating => ChannelParentalRating.GeneralAudience;

    public static void SetActiveSlot(string streamSessionId, string masterToken, string kind, string title, string? posterUrl)
    {
        Slots[ActiveSlotExternalId] = new ActiveChannelSlot(
            StreamSessionId: streamSessionId,
            MasterToken: masterToken,
            Kind: kind,
            Title: string.IsNullOrWhiteSpace(title) ? "DirectStream" : title,
            PosterUrl: posterUrl);
    }

    public InternalChannelFeatures GetChannelFeatures() =>
        new()
        {
            ContentTypes = [ChannelMediaContentType.Movie, ChannelMediaContentType.Episode, ChannelMediaContentType.Clip],
            MediaTypes = [ChannelMediaType.Video],
            MaxPageSize = 10,
            SupportsContentDownloading = false,
            SupportsSortOrderToggle = false
        };

    public bool IsEnabledFor(string userId) => true;

    public Task<ChannelItemResult> GetChannelItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
    {
        Slots.TryGetValue(ActiveSlotExternalId, out var slot);
        var title = slot?.Title ?? "DirectStream Active Stream";

        var item = new ChannelItemInfo
        {
            Id = ActiveSlotExternalId,
            Name = title,
            Type = ChannelItemType.Media,
            ContentType = ChannelMediaContentType.Movie,
            MediaType = ChannelMediaType.Video,
            ImageUrl = slot?.PosterUrl,
            IsLiveStream = false
        };

        return Task.FromResult(new ChannelItemResult
        {
            Items = [item],
            TotalRecordCount = 1
        });
    }

    public Task<IEnumerable<MediaSourceInfo>> GetChannelItemMediaInfo(string id, CancellationToken cancellationToken)
    {
        if (!Slots.TryGetValue(id, out var slot))
        {
            return Task.FromResult<IEnumerable<MediaSourceInfo>>([]);
        }

        var endpoint = slot.Kind == "mp4" ? "media.mp4" : "master.m3u8";
        var loopbackUrl =
            $"http://127.0.0.1:{_applicationHost.HttpPort}/DirectStream/stream/{Uri.EscapeDataString(slot.StreamSessionId)}/{endpoint}?t={Uri.EscapeDataString(slot.MasterToken)}";

        var mediaSource = new MediaSourceInfo
        {
            Id = $"ds-{slot.StreamSessionId}",
            Name = slot.Title,
            Path = loopbackUrl,
            Protocol = MediaProtocol.Http,
            Container = slot.Kind == "mp4" ? "mp4" : "hls",
            IsRemote = true,
            IsInfiniteStream = false,
            // Force server-side direct-stream/remux/transcode via loopback so ANY TV client
            // (Android TV, webOS, Tizen, Apple TV) plays seamlessly regardless of NAT/reverse proxy.
            SupportsDirectPlay = false,
            SupportsDirectStream = true,
            SupportsTranscoding = true,
            SupportsProbing = true,
            ReadAtNativeFramerate = false
        };

        return Task.FromResult<IEnumerable<MediaSourceInfo>>([mediaSource]);
    }

    public Task<DynamicImageResponse> GetChannelImage(ImageType type, CancellationToken cancellationToken)
    {
        var assembly = typeof(DirectStreamPlugin).Assembly;
        var stream = assembly.GetManifestResourceStream($"{typeof(DirectStreamPlugin).Namespace}.Configuration.thumb.png");
        if (stream is null)
        {
            return Task.FromResult(new DynamicImageResponse { HasImage = false });
        }

        return Task.FromResult(new DynamicImageResponse
        {
            HasImage = true,
            Stream = stream,
            Format = MediaBrowser.Model.Drawing.ImageFormat.Png
        });
    }

    public IEnumerable<ImageType> GetSupportedChannelImages() => [ImageType.Primary, ImageType.Thumb];

    private sealed record ActiveChannelSlot(
        string StreamSessionId,
        string MasterToken,
        string Kind,
        string Title,
        string? PosterUrl);
}
