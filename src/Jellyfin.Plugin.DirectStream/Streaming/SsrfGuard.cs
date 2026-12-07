using System.Net;
using System.Net.Sockets;

namespace Jellyfin.Plugin.DirectStream.Streaming;

/// <summary>
/// Validates upstream stream URLs to prevent SSRF against localhost, link-local metadata endpoints,
/// or private LAN addresses.
/// </summary>
public static class SsrfGuard
{
    public static bool IsSafePublicHttpUri(Uri? uri, bool allowLoopbackForTests = false)
    {
        if (uri is null || !uri.IsAbsoluteUri)
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var host = uri.DnsSafeHost;
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        if (!allowLoopbackForTests
            && (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
                || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (IPAddress.TryParse(host, out var ip))
        {
            return IsSafeIpAddress(ip, allowLoopbackForTests);
        }

        return true;
    }

    public static bool IsSafeIpAddress(IPAddress ip, bool allowLoopbackForTests = false)
    {
        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (IPAddress.IsLoopback(ip))
        {
            return allowLoopbackForTests;
        }

        if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.None))
        {
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            // 0.0.0.0/8, 10.0.0.0/8, 127.0.0.0/8
            if (b[0] is 0 or 10 or 127)
            {
                return false;
            }

            // 169.254.0.0/16 (link-local / cloud metadata)
            if (b[0] == 169 && b[1] == 254)
            {
                return false;
            }

            // 172.16.0.0/12
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
            {
                return false;
            }

            // 192.168.0.0/16
            if (b[0] == 192 && b[1] == 168)
            {
                return false;
            }

            // 100.64.0.0/10 (CGNAT)
            if (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
            {
                return false;
            }

            return true;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6UniqueLocal)
            {
                return false;
            }
        }

        return true;
    }
}
