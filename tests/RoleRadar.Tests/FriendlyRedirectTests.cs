using System.Net;
using Microsoft.Data.Sqlite;
using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>Round 3, PR 12: names people guess or share redirect permanently to the page that has them.</summary>
public sealed class FriendlyRedirectTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-redirects-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;
    private HttpClient _noFollow = null!;

    public async Task InitializeAsync()
    {
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });
        _noFollow = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = _app.Http.BaseAddress };
    }

    [Theory]
    [InlineData("/articles", "/blog")]
    [InlineData("/Articles/", "/blog")]
    [InlineData("/how-it-works", "/about")]
    [InlineData("/how-we-score", "/methodology")]
    [InlineData("/privacy-policy", "/privacy")]
    [InlineData("/articles?utm_source=x", "/blog?utm_source=x")]
    [InlineData("/role/reed-57682088", "/roles/reed-57682088")]
    public async Task A_guessed_name_redirects_permanently(string path, string to)
    {
        using var response = await _noFollow.GetAsync(path);

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal(to, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Every_redirect_lands_on_a_page_that_exists()
    {
        foreach (var to in FriendlyRedirects.Paths.Values.Distinct())
        {
            // A page that exists is anything but 404: /blog answers 503 here, where the test app has no blog database.
            using var response = await _app.Http.GetAsync(to);
            Assert.True(response.StatusCode != HttpStatusCode.NotFound, $"{to} gave 404");
        }
    }

    public async Task DisposeAsync()
    {
        _noFollow.Dispose();
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
