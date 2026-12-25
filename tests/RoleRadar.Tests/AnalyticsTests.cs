using RoleRadar.Web;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #186: Google Analytics 4 replaces Umami. The site loads only its own small script; Google's tag loads after the visitor
/// accepts, so the policy allows Google's origins but nothing from Google is in the page itself.
/// </summary>
public class AnalyticsTests
{
    private const string Id = "G-Z65D8Y4JLX";

    [Fact]
    public void A_configured_measurement_id_and_domain_switch_analytics_on()
    {
        var analytics = new SiteAnalytics(new AnalyticsOptions { GoogleMeasurementId = Id, Domain = "roleradar.uk" });

        Assert.True(analytics.Enabled);
        Assert.Equal(Id, analytics.MeasurementId);
        Assert.Equal("roleradar.uk", analytics.Domain);
    }

    [Fact]
    public void The_policy_lets_google_tag_load_and_send_and_changes_nothing_else()
    {
        var policy = new SiteAnalytics(new AnalyticsOptions { GoogleMeasurementId = Id, Domain = "roleradar.uk" }).ContentSecurityPolicy;

        Assert.Contains("script-src 'self' https://www.googletagmanager.com;", policy);
        Assert.Contains("connect-src 'self' https://*.google-analytics.com https://*.analytics.google.com https://*.googletagmanager.com;", policy);
        Assert.Contains("img-src 'self' data: https://*.google-analytics.com https://*.googletagmanager.com;", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.DoesNotContain("umami", policy);
    }

    [Theory]
    [InlineData(null, "roleradar.uk")]
    [InlineData("", "roleradar.uk")]
    [InlineData("UA-12345-1", "roleradar.uk")]              // the old Universal Analytics ids no longer collect anything
    [InlineData("G-Z65D\"><script>", "roleradar.uk")]       // a bad setting can't inject markup
    [InlineData(Id, "")]                                    // without a domain, local runs would be counted
    [InlineData(Id, "roleradar.uk\" onload=\"x")]
    public void Without_a_valid_id_and_domain_nothing_loads_and_the_policy_stays_self_only(string? id, string domain)
    {
        var analytics = new SiteAnalytics(new AnalyticsOptions { GoogleMeasurementId = id, Domain = domain });

        Assert.False(analytics.Enabled);
        Assert.Null(analytics.MeasurementId);
        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, analytics.ContentSecurityPolicy);
    }

    private static string Script() => File.ReadAllText(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "wwwroot", "js", "analytics.js"));

    [Fact]
    public void The_script_sends_page_addresses_without_their_query_string()
    {
        var script = Script();

        Assert.Contains("x.origin + x.pathname", script);
        Assert.DoesNotContain("location.search", script);
        Assert.DoesNotContain("location.href", script.Replace("clean(location.href)", ""));   // only ever passed through clean()
        // Google's tag counts the first page itself, so the clean address is set before its config
        var set = script.IndexOf("gtag(\"set\", { page_location: lastPage", StringComparison.Ordinal);
        Assert.InRange(set, 0, script.IndexOf("gtag(\"config\"", StringComparison.Ordinal));
    }

    [Fact]
    public void The_script_turns_off_google_signals_and_ad_personalisation()
    {
        var script = Script();

        Assert.Contains("allow_google_signals: false", script);
        Assert.Contains("allow_ad_personalization_signals: false", script);
        Assert.Contains("ad_storage: \"denied\"", script);
    }

    [Fact]
    public void Google_tag_is_added_in_one_place_only_after_the_visitor_accepts()
    {
        var script = Script();
        var load = script.IndexOf("https://www.googletagmanager.com/gtag/js", StringComparison.Ordinal);

        Assert.Equal(load, script.LastIndexOf("https://www.googletagmanager.com/gtag/js", StringComparison.Ordinal));
        Assert.InRange(load, script.IndexOf("function start()", StringComparison.Ordinal), script.IndexOf("function stop()", StringComparison.Ordinal));
        Assert.Contains("if (current() === \"granted\") start();", script);
    }
}

/// <summary>#186, served: the banner and the site's own script are in the page, the header allows Google, and off means off.</summary>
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
            ["Analytics:GoogleMeasurementId"] = "",
        });
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/privacy")]
    public async Task Production_settings_load_the_consent_script_and_banner_and_the_header_allows_google(string path)
    {
        using var response = await _on.Http.GetAsync(path);
        var page = await response.Content.ReadAsStringAsync();

        Assert.Contains("data-measurement-id=\"G-Z65D8Y4JLX\"", page);
        Assert.Contains("data-domain=\"roleradar.uk\"", page);
        Assert.Matches("<script defer src=\"[^\"]*js/analytics[^\"]*\\.js\"", page);
        Assert.Contains("id=\"consent\"", page);
        Assert.DoesNotContain("googletagmanager.com/gtag", page);       // Google's tag is never in the page itself
        Assert.DoesNotContain("umami", page, StringComparison.OrdinalIgnoreCase);
        var csp = string.Join(" ", response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("https://www.googletagmanager.com", csp);
        Assert.Contains("https://*.google-analytics.com", csp);
    }

    [Fact]
    public async Task The_banner_starts_hidden_survives_page_changes_and_offers_reject_as_plainly_as_accept()
    {
        var page = await _on.Http.GetStringAsync("/");
        var banner = page[page.IndexOf("id=\"consent\"", StringComparison.Ordinal)..];
        banner = banner[..banner.IndexOf("</section>", StringComparison.Ordinal)];

        Assert.Contains("data-permanent", banner);
        Assert.Contains("hidden", banner);
        Assert.Contains("<button type=\"button\" class=\"btn btn--small btn--ghost\" data-consent=\"denied\">Reject</button>", banner);
        Assert.Contains("<button type=\"button\" class=\"btn btn--small btn--ghost\" data-consent=\"granted\">Accept</button>", banner);
        Assert.Contains("href=\"/cookies\"", banner);
    }

    [Fact]
    public async Task With_no_id_the_page_and_header_carry_nothing_from_google_and_no_banner()
    {
        using var response = await _off.Http.GetAsync("/");
        var page = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("js/analytics", page);
        Assert.DoesNotContain("data-measurement-id", page);
        Assert.DoesNotContain("id=\"consent\"", page);
        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, string.Join(" ", response.Headers.GetValues("Content-Security-Policy")));
    }

    [Fact]
    public async Task The_privacy_and_cookie_pages_describe_google_analytics_and_consent_and_no_longer_umami()
    {
        foreach (var path in new[] { "/privacy", "/cookies", "/about", "/" })
        {
            var page = await _on.Http.GetStringAsync(path);
            Assert.DoesNotContain("umami", page, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("no analytics", page, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("without cookies", page, StringComparison.OrdinalIgnoreCase);
        }
        var privacy = await _on.Http.GetStringAsync("/privacy");
        Assert.Contains("Google Analytics", privacy);
        Assert.Contains("only if you accept", privacy);
        var cookies = await _on.Http.GetStringAsync("/cookies");
        Assert.Contains("<code>_ga</code>", cookies);
        Assert.Contains("<code>_ga_Z65D8Y4JLX</code>", cookies);
        Assert.Contains("data-consent=\"granted\"", cookies);
        Assert.Contains("data-consent=\"denied\"", cookies);
        Assert.Contains("data-consent-status", cookies);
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
