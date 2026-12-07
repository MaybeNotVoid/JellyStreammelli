using System.Text.Json;
using Jellyfin.Plugin.DirectStream.Configuration;
using Jellyfin.Plugin.DirectStream.Models;
using Jellyfin.Plugin.DirectStream.Providers;
using Jellyfin.Plugin.DirectStream.Streaming;
using Jellyfin.Plugin.DirectStream.Tests.TestHelpers;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.DirectStream.Tests.Streaming;

public sealed class StreamSessionStoreTests
{
    [Fact]
    public async Task Store_EnforcesCapacityAndUserOwnershipAndCleansExpired()
    {
        var now = DateTimeOffset.UtcNow;
        var config = new PluginConfiguration { MaxActiveSessions = 2, SessionIdleTimeoutMinutes = 5 };
        var fakeProvider = new StubProvider();
        var store = new StreamSessionStore(
            new TestConfigProvider(config),
            fakeProvider,
            NullLogger<StreamSessionStore>.Instance,
            clock: () => now);

        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        var s1 = store.Create(userA, "streamingcommunity", new ResolvedStreamResult { RemoteSessionId = "r1", Url = "https://cdn.example.com/1.m3u8" });
        now = now.AddSeconds(1);
        var s2 = store.Create(userA, "streamingcommunity", new ResolvedStreamResult { RemoteSessionId = "r2", Url = "https://cdn.example.com/2.m3u8" });
        now = now.AddSeconds(1);
        var s3 = store.Create(userB, "streamingcommunity", new ResolvedStreamResult { RemoteSessionId = "r3", Url = "https://cdn.example.com/3.m3u8" });

        Assert.Equal(2, store.Count);
        Assert.Null(store.TryGetActive(s1.SessionId));
        Assert.NotNull(store.TryGetActive(s2.SessionId));
        Assert.NotNull(store.TryGetActive(s3.SessionId));

        // User A cannot delete User B's session
        Assert.False(await store.RemoveForUserAsync(s3.SessionId, userA, CancellationToken.None));
        Assert.True(await store.RemoveForUserAsync(s3.SessionId, userB, CancellationToken.None));

        now = now.AddMinutes(10);
        Assert.Equal(1, store.PurgeExpired());
        Assert.Equal(0, store.Count);
    }

    private sealed class StubProvider : IStreamProvider
    {
        public Task<ProviderHealthDto> CheckHealthAsync(CancellationToken ct) => Task.FromResult(new ProviderHealthDto { Healthy = true });
        public Task<IReadOnlyList<string>> GetAvailableSitesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(["streamingcommunity"]);
        public Task<IReadOnlyList<SearchResultItem>> SearchAsync(string site, string query, CancellationToken ct) => Task.FromResult<IReadOnlyList<SearchResultItem>>([]);
        public Task<IReadOnlyList<SeasonItemDto>> GetSeasonsAsync(string site, JsonElement payload, CancellationToken ct) => Task.FromResult<IReadOnlyList<SeasonItemDto>>([]);
        public Task<ResolvedStreamResult> ResolveAsync(string site, JsonElement payload, int? season, int? episode, CancellationToken ct) => Task.FromResult(new ResolvedStreamResult());
        public Task CloseRemoteSessionAsync(string remoteSessionId, CancellationToken ct) => Task.CompletedTask;
    }
}
