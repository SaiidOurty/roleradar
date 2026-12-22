using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>#144: cookieless Umami analytics, loaded only when a website id is configured, and allowed by the CSP.</summary>
public class AnalyticsTests
{
    private const string Id = "f40156b7-3aa7-4edb-bf89-10f45bd7e5d3";

    [Fact]
    public void A_configured_id_gives_a_deferred_script_limited_to_the_site_and_honouring_do_not_track_without_query_strings()
    {
        var analytics = new SiteAnalytics(new AnalyticsOptions { UmamiWebsiteId = Id, Domain = "roleradar.uk" });

        Assert.True(analytics.Enabled);
        Assert.Equal(
            $"<script defer src=\"https://cloud.umami.is/script.js\" data-website-id=\"{Id}\" data-domains=\"roleradar.uk\" data-do-not-track=\"true\" data-exclude-search=\"true\"></script>",
            analytics.ScriptTag);
    }

    [Fact]
    public void The_policy_lets_the_script_load_from_umami_and_send_only_to_its_gateway()
    {
        var policy = new SiteAnalytics(new AnalyticsOptions { UmamiWebsiteId = Id, Domain = "roleradar.uk" }).ContentSecurityPolicy;

        Assert.Contains("script-src 'self' https://cloud.umami.is;", policy);
        Assert.Contains("connect-src 'self' https://gateway.umami.is;", policy);
        Assert.Contains("frame-ancestors 'none'", policy);      // the rest of the policy is unchanged
    }

    [Theory]
    [InlineData(null, "roleradar.uk")]
    [InlineData("", "roleradar.uk")]
    [InlineData("not-a-guid\"><script>", "roleradar.uk")]   // a bad setting can't inject markup
    [InlineData(Id, "")]                                    // without a domain, local runs would be counted
    [InlineData(Id, "roleradar.uk\" onload=\"x")]
    public void Without_a_valid_id_and_domain_nothing_loads_and_the_policy_stays_self_only(string? id, string domain)
    {
        var analytics = new SiteAnalytics(new AnalyticsOptions { UmamiWebsiteId = id, Domain = domain });

        Assert.False(analytics.Enabled);
        Assert.Equal("", analytics.ScriptTag);
        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, analytics.ContentSecurityPolicy);
    }
}

/// <summary>#144, served: the head carries the script, the header allows it, and switching it off removes both.</summary>
public sealed class ServedAnalyticsTests : IAsyncLifetime
{
    private readonly string _fileOn = Path.Combine(Path.GetTempPath(), $"roleradar-analytics-on-{Guid.NewGuid():N}.db");
    private readonly string _fileOff = Path.Combine(Path.GetTempPath(), $"roleradar-analytics-off-{Guid.NewGuid():N}.db");
    private RealApp _on = null!;
    private RealApp _off = null!;

    public async Task InitializeAsync()
    {
        _on = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_fileOn}" });
        _off = await RealApp.StartAsync(new Dictionary<string, string>
        {
            ["ConnectionStrings:RoleRadar"] = $"Data Source={_fileOff}",
            ["Analytics:UmamiWebsiteId"] = "",
        });
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/privacy")]
    public async Task Production_settings_load_umami_on_every_page_and_the_header_allows_it(string path)
    {
        using var response = await _on.Http.GetAsync(path);
        var page = await response.Content.ReadAsStringAsync();

        Assert.Contains("src=\"https://cloud.umami.is/script.js\"", page);
        Assert.Contains("data-domains=\"roleradar.uk\"", page);
        var csp = string.Join(" ", response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("https://cloud.umami.is", csp);
        Assert.Contains("https://gateway.umami.is", csp);
    }

    [Fact]
    public async Task With_no_id_the_page_and_header_carry_nothing_from_umami()
    {
        using var response = await _off.Http.GetAsync("/");

        Assert.DoesNotContain("umami", await response.Content.ReadAsStringAsync());
        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, string.Join(" ", response.Headers.GetValues("Content-Security-Policy")));
    }

    [Fact]
    public async Task The_privacy_and_cookie_pages_name_umami_and_no_longer_say_there_is_no_analytics()
    {
        foreach (var path in new[] { "/privacy", "/cookies", "/about" })
        {
            var page = await _on.Http.GetStringAsync(path);
            Assert.DoesNotContain("no analytics", page, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("loads nothing from other companies", page);
        }
        Assert.Contains("Umami", await _on.Http.GetStringAsync("/privacy"));
        Assert.Contains("Umami", await _on.Http.GetStringAsync("/cookies"));
    }

    public async Task DisposeAsync()
    {
        await _on.DisposeAsync();
        await _off.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var db in new[] { _fileOn, _fileOff })
            foreach (var f in new[] { db, db + "-wal", db + "-shm" }) File.Delete(f);
    }
}
