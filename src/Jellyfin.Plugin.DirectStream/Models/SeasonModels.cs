using System.Text.Json;

namespace Jellyfin.Plugin.DirectStream.Models;

public sealed class SeasonsRequestDto
{
    public string Site { get; set; } = string.Empty;

    public JsonElement Payload { get; set; }
}

public sealed class EpisodeItemDto
{
    public int Number { get; set; }

    public string Name { get; set; } = string.Empty;
}

public sealed class SeasonItemDto
{
    public int Number { get; set; }

    public string Name { get; set; } = string.Empty;

    public IReadOnlyList<EpisodeItemDto> Episodes { get; set; } = [];
}

public sealed class SeasonsResponseDto
{
    public string Site { get; set; } = string.Empty;

    public IReadOnlyList<SeasonItemDto> Seasons { get; set; } = [];
}
