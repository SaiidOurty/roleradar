using System.Net;
using Microsoft.Data.Sqlite;
using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;

namespace RoleRadar.Tests;

/// <summary>The roles page reads its filters from its URL and writes them back (#72): a refresh or a copied link shows the same roles.</summary>
public sealed class RoleListLinkTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-links-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public void The_page_filters_and_the_search_they_make_go_both_ways()
    {
        var search = new RoleQuery(Q: "react", Category: "javascript", VisaSponsor: true, Mode: WorkMode.Hybrid,
            Contract: true, Ir35: Ir35.Outside, Verdict: Verdict.MixedSignals, Radius: 50, IncludeRemote: false, IncludeUnlocated: true,
            Skills: SkillSet.Of("C#", "SQL"));

        var (filters, ignored) = RoleListFilters.FromLink(new RoleQueryLink.Reading(search, "Leeds", []));

        Assert.Empty(ignored);
        Assert.Equal(("react", "MixedSignals", "Hybrid", "outside", true), (filters.Query, filters.Verdict, filters.Mode, filters.Terms, filters.SponsorsOnly));
        Assert.Equal((50, false, true), (filters.Radius, filters.IncludeRemote, filters.IncludeUnlocated));
        Assert.Equal(["C#", "SQL"], filters.Skills.Order(StringComparer.Ordinal));
        Assert.Equal(search, filters.ToQuery("javascript", near: null));
    }

    [Theory]
    [InlineData(false, null, "permanent")]
    [InlineData(true, null, "contract")]
    [InlineData(null, Ir35.Outside, "outside")]
    [InlineData(null, null, "")]
    public void Contract_and_ir35_become_the_one_terms_choice(bool? contract, Ir35? ir35, string terms) =>
        Assert.Equal(terms, RoleListFilters.FromLink(new RoleQueryLink.Reading(new RoleQuery(Contract: contract, Ir35: ir35), null, [])).Filters.Terms);

    [Fact]
    public void Values_the_page_has_no_control_for_are_left_out_and_named()
    {
        var problems = new[] { new RoleQueryLink.Problem("mode", "…"), new RoleQueryLink.Problem("near", "…") };
        var reading = new RoleQueryLink.Reading(new RoleQuery(MinScore: 70, Contract: true, Ir35: Ir35.Inside), null, problems);

        var (filters, ignored) = RoleListFilters.FromLink(reading);

        // The place box deals with near itself (a full postcode is replaced by its district), so it isn't named here.
        Assert.Equal(["mode", "minScore", "ir35"], ignored);
        Assert.Equal("contract", filters.Terms);
        Assert.Equal(new RoleQuery(Contract: true, Radius: RoleQuery.DefaultRadius), filters.ToQuery(null, near: null));
    }

    [Fact]
    public void A_link_with_values_left_out_is_cleaned_to_the_search_the_page_shows()
    {
        var read = RoleQueryLink.Read(name => name switch { "q" => "react", "mode" => "sometimes", "minScore" => "70", "radius" => "7", _ => null });

        var (filters, ignored) = RoleListFilters.FromLink(read);

        Assert.Equal(["mode", "radius", "minScore"], ignored);
        Assert.Equal("category=all&q=react", filters.ToQuery(null, near: null).ToQueryString());
    }

    [Fact]
    public async Task A_link_sets_every_filter_on_the_page()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/?category=all&q=Developer&verdict=likelyreal&mode=remote&contract=true&ir35=outside"));

        Assert.Contains("value=\"Developer\"", page);
        Assert.Matches("<option value=\"LikelyReal\" selected", page);
        Assert.Matches("<option value=\"Remote\" selected", page);
        Assert.Matches("<option value=\"outside\" selected", page);
        Assert.Contains("UK tech roles on the radar", page);
        Assert.DoesNotContain("couldn't use", page);
        // The RSS link and the category links carry the same search.
        Assert.Matches(@"feed\.xml\?category=all&q=Developer&mode=remote&contract=true&ir35=outside&verdict=likelyreal", page);
        Assert.Matches(@"href=""/\?category=python&q=Developer&[^""]*verdict=likelyreal#roles""", page);
    }

    [Fact]
    public async Task A_bad_or_stale_value_is_left_out_with_a_notice_not_an_error()
    {
        using var response = await _app.Http.GetAsync("/?q=Developer&mode=sometimes&verdict=great&radius=10");
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("This link had filters the page couldn't use, so they were left out: mode, verdict, radius.", page);
        Assert.Contains("value=\"Developer\"", page);
    }

    [Fact]
    public async Task The_page_without_a_link_shows_no_notice()
    {
        var page = await _app.Http.GetStringAsync("/");

        Assert.DoesNotContain("couldn't use", WebUtility.HtmlDecode(page));
        Assert.Contains("href=\"/?category=python#roles\"", page);   // category links carry nothing else
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
