using Microsoft.Data.Sqlite;

namespace RoleRadar.Tests;

/// <summary>F6.1 (#209) in the real app: the profile page is served, kept out of search, and linked from every page.</summary>
public sealed class ProfilePageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-profile-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task The_profile_page_is_served_but_not_indexed_and_says_it_stays_in_the_browser()
    {
        var page = await _app.Http.GetStringAsync("/profile");

        Assert.Contains("What you&#x27;re looking for", page);
        Assert.Contains("Saved only in this browser", page);
        Assert.Contains("Disallow: /profile", await _app.Http.GetStringAsync("/robots.txt"));   // like /applied and /searches
        Assert.DoesNotContain("/profile", await _app.Http.GetStringAsync("/sitemap.xml"));
    }

    [Fact]
    public async Task Every_page_links_to_it_and_the_privacy_policy_names_its_storage()
    {
        Assert.Contains("href=\"/profile\"", await _app.Http.GetStringAsync("/about"));
        Assert.Contains("roleradar.profile.v1", await _app.Http.GetStringAsync("/privacy"));
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
