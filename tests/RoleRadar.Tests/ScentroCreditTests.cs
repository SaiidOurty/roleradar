using System.Net;
using Microsoft.Data.Sqlite;

namespace RoleRadar.Tests;

/// <summary>The footer credits Scentro, as every Scentro site does, and never as a link (no sitewide backlink).</summary>
public sealed class ScentroCreditTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-credit-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Theory]
    [InlineData("/")]
    [InlineData("/about")]
    public async Task Every_page_footer_says_managed_by_scentro_without_linking_to_it(string path)
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync(path));

        Assert.Contains("<span class=\"scentro-credit\">", page);
        Assert.Contains("<span>Managed by</span>", page);
        Assert.Contains("aria-label=\"Scentro.pl\"", page);
        Assert.DoesNotContain("href=\"https://scentro", page);
        Assert.DoesNotContain("A portfolio project by", page);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
