using System.Net;
using Jellyfin.Plugin.DirectStream.Channels;
using Jellyfin.Plugin.DirectStream.Providers;
using Jellyfin.Plugin.DirectStream.Resilience;
using Jellyfin.Plugin.DirectStream.Services;
using Jellyfin.Plugin.DirectStream.Streaming;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.DirectStream;

/// <summary>
/// Registers DirectStream services, named HttpClients, resilience components, and background cleanup.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public const string VibraVidHttpClientName = "DirectStream.VibraVidApi";
    public const string UpstreamProxyHttpClientName = "DirectStream.UpstreamProxy";

    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddHttpClient(VibraVidHttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                PooledConnectionIdleTimeout = TimeSpan.FromSeconds(45),
                MaxConnectionsPerServer = 16,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            });

        serviceCollection.AddHttpClient(UpstreamProxyHttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                PooledConnectionIdleTimeout = TimeSpan.FromSeconds(45),
                MaxConnectionsPerServer = 32,
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            });

        serviceCollection.AddSingleton<IConfigurationProvider, PluginConfigurationProvider>();
        serviceCollection.AddSingleton<CircuitBreaker>();
        serviceCollection.AddSingleton<IStreamProvider, VibraVidRemoteProvider>();
        serviceCollection.AddSingleton<MediaMatcherService>();
        serviceCollection.AddSingleton<SearchCoordinatorService>();
        serviceCollection.AddSingleton<SeasonsCacheService>();

        serviceCollection.AddSingleton<HmacUrlSigner>();
        serviceCollection.AddSingleton<HlsManifestRewriter>();
        serviceCollection.AddSingleton<StreamSessionStore>();
        serviceCollection.AddSingleton<UpstreamProxyService>();
        serviceCollection.AddSingleton<IChannel, DirectStreamChannel>();
        serviceCollection.AddSingleton<RemoteCastService>();
        serviceCollection.AddHostedService<SessionCleanupHostedService>();
    }
}
