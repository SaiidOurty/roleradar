using Microsoft.AspNetCore.Http;
using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>#122: the old sslip address answers with a permanent redirect to the public address, keeping path and query.</summary>
public class LegacyHostRedirectTests
{
    private const string Old = "roleradar.75.119.130.52.sslip.io";
    private static readonly LegacyHostRedirect Redirect = new(new Uri("https://roleradar.uk"), [Old]);

    [Theory]
    [InlineData("GET", "/roles/reed-1", "?category=dotnet&near=Leeds", 301, "https://roleradar.uk/roles/reed-1?category=dotnet&near=Leeds")]
    [InlineData("HEAD", "/", "", 301, "https://roleradar.uk/")]
    [InlineData("GET", "/feed.xml", "?q=c%23", 301, "https://roleradar.uk/feed.xml?q=c%23")]
    [InlineData("POST", "/_blazor/negotiate", "?negotiateVersion=1", 308, "https://roleradar.uk/_blazor/negotiate?negotiateVersion=1")]
    public void The_old_address_redirects_to_the_same_path_and_query(string method, string path, string query, int status, string location)
    {
        var to = Redirect.For(Old, method, path, query);

        Assert.NotNull(to);
        Assert.Equal(status, to.Value.Status);
        Assert.Equal(location, to.Value.Location);
    }

    [Theory]
    [InlineData("ROLERADAR.75.119.130.52.SSLIP.IO")]   // host names aren't case-sensitive
    [InlineData("roleradar.75.119.130.52.sslip.io:443")]
    public void The_old_address_matches_in_any_case_and_with_a_port(string host) =>
        Assert.NotNull(Redirect.For(host, "GET", "/", ""));

    [Theory]
    [InlineData("roleradar.uk")]
    [InlineData("www.roleradar.uk")]
    [InlineData("localhost")]          // Docker's health check
    [InlineData("localhost:8080")]
    [InlineData("10.0.1.7:8080")]       // the container's internal address
    [InlineData("")]
    public void Other_addresses_are_served_normally(string host) =>
        Assert.Null(Redirect.For(host, "GET", "/health", ""));

    [Fact]
    public void Without_a_public_address_or_old_hosts_nothing_redirects()
    {
        Assert.Null(new LegacyHostRedirect(null, [Old]).For(Old, "GET", "/", ""));
        Assert.Null(new LegacyHostRedirect(new Uri("https://roleradar.uk"), []).For(Old, "GET", "/", ""));
    }

    [Fact]
    public void The_public_address_is_never_redirected_even_if_listed()
    {
        var redirect = new LegacyHostRedirect(new Uri("https://roleradar.uk"), ["roleradar.uk", Old]);
        Assert.Null(redirect.For("roleradar.uk", "GET", "/", ""));
    }

    [Fact]
    public void Www_listed_with_the_old_address_goes_to_the_apex_too()   // #124: one canonical host
    {
        var redirect = new LegacyHostRedirect(new Uri("https://roleradar.uk"), LegacyHostRedirect.Hosts(Old + ",www.roleradar.uk"));

        Assert.Equal((301, "https://roleradar.uk/insights?category=data"), redirect.For("www.roleradar.uk", "GET", "/insights", "?category=data"));
        Assert.Equal(301, redirect.For(Old, "GET", "/", "")!.Value.Status);
        Assert.Null(redirect.For("roleradar.uk", "GET", "/", ""));
    }

    [Fact]
    public void The_hosts_setting_is_a_comma_separated_list() =>
        Assert.Equal(["a.example", "b.example"], LegacyHostRedirect.Hosts(" a.example , b.example,, "));

    [Fact]
    public async Task The_middleware_answers_with_the_redirect_and_skips_the_rest_of_the_pipeline()
    {
        var http = new DefaultHttpContext();
        http.Request.Method = "GET";
        http.Request.Host = new HostString(Old);
        http.Request.Path = "/insights";
        http.Request.QueryString = new QueryString("?category=data");
        var nextRan = false;

        await Redirect.InvokeAsync(http, _ => { nextRan = true; return Task.CompletedTask; });

        Assert.False(nextRan);
        Assert.Equal(301, http.Response.StatusCode);
        Assert.Equal("https://roleradar.uk/insights?category=data", http.Response.Headers.Location.ToString());
    }

    [Fact]
    public async Task The_middleware_passes_other_addresses_through()
    {
        var http = new DefaultHttpContext();
        http.Request.Host = new HostString("roleradar.uk");
        var nextRan = false;

        await Redirect.InvokeAsync(http, _ => { nextRan = true; return Task.CompletedTask; });

        Assert.True(nextRan);
        Assert.Equal(200, http.Response.StatusCode);
    }
}
