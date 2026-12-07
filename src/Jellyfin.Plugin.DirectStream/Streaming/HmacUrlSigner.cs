using System.Security.Cryptography;
using System.Text;

namespace Jellyfin.Plugin.DirectStream.Streaming;

/// <summary>
/// Signs and verifies ephemeral, per-process HMAC-SHA256 URL tokens so the streaming proxy
/// can only fetch URLs explicitly minted by the server for an active session.
/// </summary>
public sealed class HmacUrlSigner
{
    private readonly byte[] _secretKey;
    private readonly Func<DateTimeOffset> _clock;

    public HmacUrlSigner(byte[]? secretKey = null, Func<DateTimeOffset>? clock = null)
    {
        _secretKey = secretKey is { Length: >= 16 }
            ? secretKey
            : RandomNumberGenerator.GetBytes(32);
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public string SignUrl(string sessionId, string targetUrl, TimeSpan ttl)
    {
        var exp = _clock().Add(ttl).ToUnixTimeSeconds();
        var payload = $"{sessionId}\n{exp}\n{targetUrl}";
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var mac = ComputeHmac(payloadBytes);

        return $"{Base64UrlEncode(payloadBytes)}.{Base64UrlEncode(mac)}";
    }

    public bool TryVerifyUrl(string token, string expectedSessionId, out string targetUrl)
    {
        targetUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var dot = token.IndexOf('.');
        if (dot <= 0 || dot >= token.Length - 1)
        {
            return false;
        }

        byte[] payloadBytes;
        byte[] presentedMac;
        try
        {
            payloadBytes = Base64UrlDecode(token[..dot]);
            presentedMac = Base64UrlDecode(token[(dot + 1)..]);
        }
        catch (FormatException)
        {
            return false;
        }

        var expectedMac = ComputeHmac(payloadBytes);
        if (!CryptographicOperations.FixedTimeEquals(presentedMac, expectedMac))
        {
            return false;
        }

        var text = Encoding.UTF8.GetString(payloadBytes);
        var firstNl = text.IndexOf('\n');
        if (firstNl <= 0)
        {
            return false;
        }

        var secondNl = text.IndexOf('\n', firstNl + 1);
        if (secondNl <= firstNl + 1)
        {
            return false;
        }

        var tokenSessionId = text[..firstNl];
        if (!string.Equals(tokenSessionId, expectedSessionId, StringComparison.Ordinal))
        {
            return false;
        }

        if (!long.TryParse(text[(firstNl + 1)..secondNl], out var exp)
            || _clock().ToUnixTimeSeconds() > exp)
        {
            return false;
        }

        targetUrl = text[(secondNl + 1)..];
        return !string.IsNullOrWhiteSpace(targetUrl);
    }

    private byte[] ComputeHmac(byte[] data)
    {
        using var hmac = new HMACSHA256(_secretKey);
        return hmac.ComputeHash(data);
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static byte[] Base64UrlDecode(string input)
    {
        var padded = input.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2:
                padded += "==";
                break;
            case 3:
                padded += "=";
                break;
            case 1:
                throw new FormatException("Invalid base64url length.");
        }

        return Convert.FromBase64String(padded);
    }
}
