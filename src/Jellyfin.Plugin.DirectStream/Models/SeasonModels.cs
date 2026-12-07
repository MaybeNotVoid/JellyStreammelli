using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.DirectStream.Models;

public sealed class SeasonsRequestDto
{
    [JsonPropertyName("site")]
    public string Site { get; set; } = string.Empty;

    [JsonPropertyName("payload")]
    public JsonElement Payload { get; set; }
}

public sealed class EpisodeItemDto
{
    [JsonPropertyName("number")]
    public int Number { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}

public sealed class SeasonItemDto
{
    [JsonPropertyName("number")]
    public int Number { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("episodes")]
    public IReadOnlyList<EpisodeItemDto> Episodes { get; set; } = [];
}

public sealed class SeasonsResponseDto
{
    [JsonPropertyName("site")]
    public string Site { get; set; } = string.Empty;

    [JsonPropertyName("seasons")]
    public IReadOnlyList<SeasonItemDto> Seasons { get; set; } = [];
}
