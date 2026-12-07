using System.Text.Json;
using Jellyfin.Plugin.DirectStream.Models;

namespace Jellyfin.Plugin.DirectStream.Providers;

/// <summary>
/// Clean provider boundary decoupling DirectStream from the concrete VibraVid Remote HTTP protocol.
/// </summary>
public interface IStreamProvider
{
    Task<ProviderHealthDto> CheckHealthAsync(CancellationToken cancellationToken);

    Task<ProviderHealthDto> CheckHealthAsync(string? baseUrlOverride, string? apiKeyOverride, CancellationToken cancellationToken) =>
        CheckHealthAsync(cancellationToken);

    Task<IReadOnlyList<string>> GetAvailableSitesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<SearchResultItem>> SearchAsync(string site, string query, CancellationToken cancellationToken);

    Task<IReadOnlyList<SeasonItemDto>> GetSeasonsAsync(string site, JsonElement payload, CancellationToken cancellationToken);

    Task<ResolvedStreamResult> ResolveAsync(
        string site,
        JsonElement payload,
        int? season,
        int? episode,
        CancellationToken cancellationToken);

    Task CloseRemoteSessionAsync(string remoteSessionId, CancellationToken cancellationToken);
}
