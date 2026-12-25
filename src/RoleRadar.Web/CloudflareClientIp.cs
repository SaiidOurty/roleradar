using System.Net;

namespace RoleRadar.Web;

/// <summary>
/// The visitor's real address when roleradar.uk runs behind Cloudflare's proxy (#121). Every request then reaches the
/// server from a Cloudflare address, so the per-IP rate limits (the API, the map file) would lump thousands of visitors
/// together. Cloudflare sends the visitor's address in <c>CF-Connecting-IP</c>; it's believed only when the request
/// came from one of Cloudflare's own ranges (after Traefik, as the forwarded-headers step reports it), so nobody can
/// fake it by connecting directly. With the proxy off (today), no request comes from those ranges and nothing changes.
/// </summary>
public static class CloudflareClientIp
{
    public const string Header = "CF-Connecting-IP";

    /// <summary>When <see cref="Ranges"/> was copied; refresh from the two lists below and update this date.</summary>
    public const string RangesCheckedOn = "2026-12-25";

    /// <summary>From https://www.cloudflare.com/ips-v4 and https://www.cloudflare.com/ips-v6, as published on <see cref="RangesCheckedOn"/>.</summary>
    public static readonly IReadOnlyList<IPNetwork> Ranges = new[]
    {
        "173.245.48.0/20", "103.21.244.0/22", "103.22.200.0/22", "103.31.4.0/22", "141.101.64.0/18", "108.162.192.0/18",
        "190.93.240.0/20", "188.114.96.0/20", "197.234.240.0/22", "198.41.128.0/17", "162.158.0.0/15", "104.16.0.0/13",
        "104.24.0.0/14", "172.64.0.0/13", "131.0.72.0/22",
        "2400:cb00::/32", "2606:4700::/32", "2803:f800::/32", "2405:b500::/32", "2405:8100::/32", "2a06:98c0::/29", "2c0f:f248::/32",
    }.Select(IPNetwork.Parse).ToArray();

    public static bool IsCloudflare(IPAddress address)
    {
        var ip = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return Ranges.Any(r => r.Contains(ip));
    }

    /// <summary>Replaces the connection's address with <see cref="Header"/>'s, when Cloudflare sent the request and the header holds one address.</summary>
    public static void Apply(HttpContext http)
    {
        if (http.Connection.RemoteIpAddress is not { } from || !IsCloudflare(from)) return;
        if (http.Request.Headers[Header] is [{ } value] && IPAddress.TryParse(value.Trim(), out var visitor))
            http.Connection.RemoteIpAddress = visitor;
    }
}
