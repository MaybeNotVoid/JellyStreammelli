namespace Jellyfin.Plugin.DirectStream.Providers;

/// <summary>
/// Structured error surfaced by an upstream stream provider with HTTP status semantics.
/// </summary>
public sealed class ProviderException : Exception
{
    public ProviderException(string message, int statusCode = 502, string errorCode = "provider_error", Exception? innerException = null)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
    }

    public int StatusCode { get; }

    public string ErrorCode { get; }
}
