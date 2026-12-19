using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Web.Components.Shared;

namespace RoleRadar.Tests;

/// <summary>#100 on the real pages: all of UK tech by default, every link states its category, and the first render
/// already uses the visitor's remembered sort.</summary>
public sealed partial class DefaultCategoryPageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-default-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Theory]
    [InlineData("/", "UK tech roles on the radar")]
    [InlineData("/?category=nonsense", "UK tech roles on the radar")]
    [InlineData("/?category=dotnet", ".NET / C# roles on the radar")]
    public async Task The_roles_page_defaults_to_all_tech(string link, string heading) =>
        Assert.Contains(heading, WebUtility.HtmlDecode(await _app.Http.GetStringAsync(link)));

    [Theory]
    [InlineData("/insights")]
    [InlineData("/advertisers")]
    public async Task Insights_and_advertisers_default_to_all_tech_too(string path)
    {
        var page = await _app.Http.GetStringAsync(path);

        Assert.Matches($"href=\"{Regex.Escape(path)}\\?category=all[^\"]*\" aria-current=\"page\"", page);   // "All tech" is the one shown
        Assert.Contains($"href=\"{path}?category=dotnet", page);                                            // .NET is a stated link away
    }

    [Fact]
    public async Task Category_links_on_the_page_always_state_the_category()
    {
        var page = await _app.Http.GetStringAsync("/");

        Assert.Contains("href=\"/?category=dotnet#roles\"", page);
        Assert.DoesNotContain("href=\"/#roles\"", page);
    }

    [Fact]
    public async Task The_first_render_uses_the_sort_the_cookie_remembers()
    {
        var snapshot = await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync();
        var roles = snapshot.Roles.ToDictionary(r => r.Cluster.Key);

        var bySignal = await ShownRolesAsync(cookie: null);
        var byNewest = await ShownRolesAsync(cookie: "newest");

        Assert.NotEqual(bySignal, byNewest);   // the demo data orders differently, so the cookie made the difference
        Assert.Equal(byNewest.OrderByDescending(k => roles[k].Cluster.FirstAdvertisedAt), byNewest);
        Assert.Equal(bySignal.OrderByDescending(k => roles[k].Signal.Score).ThenByDescending(k => roles[k].Cluster.FirstAdvertisedAt), bySignal);
    }

    [Theory]
    [InlineData("nearest")]   // never remembered: it means nothing without a place
    [InlineData("loudest")]
    [InlineData("")]
    public async Task A_sort_cookie_that_cant_be_remembered_is_ignored(string value) =>
        Assert.Equal(await ShownRolesAsync(cookie: null), await ShownRolesAsync(cookie: value));

    [Theory]
    [InlineData("score", "score")]
    [InlineData("newest", "newest")]
    [InlineData("posters", "posters")]
    [InlineData("nearest", null)]
    [InlineData("NEWEST", null)]
    [InlineData(null, null)]
    public void Only_a_real_sort_other_than_nearest_is_remembered(string? value, string? remembered) =>
        Assert.Equal(remembered, RoleSort.Remembered(value));

    /// <summary>The role keys the first render lists, in order.</summary>
    private async Task<List<string>> ShownRolesAsync(string? cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/?category=all");
        if (cookie is not null) request.Headers.Add("Cookie", $"{RoleSort.CookieName}={cookie}");
        using var response = await _app.Http.SendAsync(request);
        var page = await response.Content.ReadAsStringAsync();
        var list = page[page.IndexOf("<div class=\"roles\">", StringComparison.Ordinal)..];
        return RoleLink().Matches(list).Select(m => m.Groups[1].Value).ToList();
    }

    [GeneratedRegex("""<a class="role" href="/roles/([^"]+)">""")]
    private static partial Regex RoleLink();

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
