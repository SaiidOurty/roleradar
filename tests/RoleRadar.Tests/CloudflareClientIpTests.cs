using System.Net;
using Microsoft.AspNetCore.Http;
using RoleRadar.Web;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#121: the visitor's address is read from CF-Connecting-IP only when Cloudflare itself sent the request.</summary>
public class CloudflareClientIpTests
{
    private static IPAddress? After(string from, string? header)
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse(from);
        if (header is not null) http.Request.Headers[CloudflareClientIp.Header] = header;
        CloudflareClientIp.Apply(http);
        return http.Connection.RemoteIpAddress;
    }

    [Theory]
    [InlineData("172.70.1.2")]           // 172.64.0.0/13
    [InlineData("2606:4700:10::1")]      // 2606:4700::/32
    [InlineData("::ffff:104.16.0.9")]    // an IPv4 Cloudflare address as IPv6 sees it
    public void From_cloudflare_the_header_is_the_visitor(string from) =>
        Assert.Equal(IPAddress.Parse("203.0.113.9"), After(from, "203.0.113.9"));

    [Theory]
    [InlineData("198.51.100.7")]   // anyone else: a forged header is ignored
    [InlineData("10.0.1.5")]       // the Docker network, where Traefik runs
    public void From_anywhere_else_the_header_is_ignored(string from) =>
        Assert.Equal(IPAddress.Parse(from), After(from, "203.0.113.9"));

    [Theory]
    [InlineData(null)]
    [InlineData("not an address")]
    [InlineData("203.0.113.9, 198.51.100.1")]
    public void From_cloudflare_without_one_valid_address_nothing_changes(string? header) =>
        Assert.Equal(IPAddress.Parse("172.70.1.2"), After("172.70.1.2", header));

    [Fact]
    public void The_ranges_are_dated_and_complete() =>
        Assert.Equal((15, 7), (CloudflareClientIp.Ranges.Count(r => r.BaseAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork),
                               CloudflareClientIp.Ranges.Count(r => r.BaseAddress.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)));

    [Fact]
    public void It_runs_after_the_proxy_headers_and_before_the_rate_limits()
    {
        var program = File.ReadAllText(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "Program.cs"));
        int At(string text) => program.IndexOf(text, StringComparison.Ordinal);

        Assert.InRange(At("CloudflareClientIp.Apply"), At("app.UseForwardedHeaders();") + 1, At("app.UseRateLimiter(") - 1);
    }
}
