using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Web.Components.Shared;

namespace RoleRadar.Tests;

/// <summary>Saved searches on the site (#32): their names, their new roles, and the pages that show them.</summary>
public sealed class SavedSearchPagesTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-saved-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Theory]
    [InlineData("category=all", "All UK tech roles")]
    [InlineData("category=python", "All Python roles")]
    [InlineData("category=dotnet&q=react", "“react” · .NET / C#")]
    [InlineData("category=all&mode=remote&contract=true&ir35=outside", "UK tech · Remote · Contract, outside IR35")]
    [InlineData("category=data&contract=false&verdict=likelyreal&sponsor=true", "Data · Permanent · Likely real · Visa sponsors")]
    [InlineData("category=all&near=Leeds&radius=10", "UK tech · Within 10 miles of Leeds")]
    [InlineData("category=data&skills=SQL%7CPython", "Data · Skills: Python, SQL")]
    [InlineData("category=all&near=PE1&radius=25&remote=false", "UK tech · Within 25 miles of PE1 · Not remote")]
    [InlineData("category=all&near=PE1&radius=5&unlocated=true", "UK tech · Within 5 miles of PE1 · With unlocated roles")]
    public void A_saved_search_is_named_after_what_it_finds(string query, string name) =>
        Assert.Equal(name, UiFormat.DescribeSearch(query));

    [Theory]
    [InlineData(0, 0, 0, "Everything in that file was already saved.")]
    [InlineData(2, 1, 0, "Imported: 2 applications added, 1 updated.")]
    [InlineData(0, 0, 1, "Imported: 1 saved search added.")]
    [InlineData(1, 0, 3, "Imported: 1 application added, 0 updated; 3 saved searches added.")]
    public void An_import_says_what_it_added(int added, int updated, int searches, string says) =>
        Assert.Equal(says, UiFormat.Imported(new AppliedMerge([], added, updated), new SavedSearchMerge([], searches)));

    [Fact]
    public void A_long_description_fits_a_name() =>
        Assert.True(UiFormat.DescribeSearch("category=all&q=" + new string('x', 200)).Length <= SavedSearches.MaxNameLength);

    [Fact]
    public async Task New_roles_are_counted_per_search_and_a_place_that_cant_be_looked_up_gives_no_count()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var counter = scope.ServiceProvider.GetRequiredService<SavedSearchRoles>();
        var snapshot = await scope.ServiceProvider.GetRequiredService<MarketSnapshotService>().GetAsync();
        var since = snapshot.Roles.Select(r => r.Cluster.Listings.Min(l => l.FirstSeenAt)).Order().ElementAt(snapshot.Roles.Count / 2);
        var expected = snapshot.Roles.Count(r => snapshot.IsLive(r.Cluster) && r.Cluster.Listings.Min(l => l.FirstSeenAt) > since);

        var all = new SavedSearch("a", "All", "category=all", since);
        var near = new SavedSearch("b", "Near PE1", "category=all&near=PE1&radius=100", since);
        var nowhere = new SavedSearch("c", "Somewhere", "category=all&near=Zzyzx%20Springs", since);   // needs a lookup, which fails here

        var counts = await counter.CountNewAsync([all, near, nowhere]);

        Assert.True(expected > 0);
        Assert.Equal(expected, counts["a"]);
        Assert.InRange(counts["b"]!.Value, 0, expected);
        Assert.Null(counts["c"]);
        Assert.Equal(expected, await counter.NewRoleCountAsync([all, near, nowhere]));   // a role new to two searches counts once
    }

    [Fact]
    public async Task The_searches_page_and_the_nav_link_are_there_before_the_browser_list_is_read()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/searches"));
        var home = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/"));

        Assert.Contains("Your saved searches", page);
        Assert.Contains("Reading your saved searches…", page);
        Assert.Contains("href=\"/searches\"", home);
        Assert.Matches(@">\s*Searches\s*</a>", home);   // the nav link reads just "Searches" until there are new roles
        Assert.Contains("Save this search", home);

        // Both lists say the same, accurate thing: kept in the browser, not stored by Role Radar.
        var applied = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/applied"));
        Assert.Contains("Role Radar doesn't store them", applied);
        Assert.Contains("Role Radar doesn't store them", page);
        Assert.DoesNotContain("never sees", applied);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
