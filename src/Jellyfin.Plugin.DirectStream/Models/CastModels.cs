using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.DirectStream.Models;

public sealed class RemoteSessionDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("deviceName")]
    public string DeviceName { get; set; } = string.Empty;

    [JsonPropertyName("client")]
    public string Client { get; set; } = string.Empty;

    [JsonPropertyName("userName")]
    public string UserName { get; set; } = string.Empty;

    [JsonPropertyName("isPlaying")]
    public bool IsPlaying { get; set; }

    [JsonPropertyName("nowPlayingTitle")]
    public string? NowPlayingTitle { get; set; }
}

public sealed class CastPlayRequestDto
{
    [JsonPropertyName("streamSessionId")]
    public string StreamSessionId { get; set; } = string.Empty;

    [JsonPropertyName("targetJellyfinSessionId")]
    public string? TargetJellyfinSessionId { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("posterUrl")]
    public string? PosterUrl { get; set; }
}

public sealed class CastPlayResponseDto
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("jellyfinItemId")]
    public string? JellyfinItemId { get; set; }

    [JsonPropertyName("targetSessionId")]
    public string? TargetSessionId { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}
