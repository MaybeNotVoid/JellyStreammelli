using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.DirectStream.Models;

/// <summary>
/// Payload passed by Jellyfin File Transformation plugin to callback methods.
/// </summary>
public sealed class PatchRequestPayload
{
    [JsonPropertyName("contents")]
    public string? Contents { get; set; }
}
