using System.Net;
using RoleRadar.Core;
using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>#136: the trust pages exist, are crawlable and linked from every page; thin pages carry their explanatory text.</summary>
public sealed class TrustPagesTests : IAsyncLifetime
{
    public static readonly TheoryData<string> Paths = new() { "/contact", "/privacy", "/cookies", "/terms", "/methodology", "/disclosure" };

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-trust-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string>
        {
            ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}",
            ["RoleRadar:PublicUrl"] = "https://roleradar.uk",
        });

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task Each_trust_page_is_served_crawlable_and_linked_from_the_footer(string path)
    {
        Assert.Contains(SitePages.All, p => p.Path == path && p.Crawl);

        var page = await _app.Http.GetStringAsync(path);

        Assert.Contains($"<link rel=\"canonical\" href=\"https://roleradar.uk{path}\"", page);
        Assert.DoesNotContain("noindex", page);
        Assert.Contains($"href=\"{path}\"", await _app.Http.GetStringAsync("/about"));     // the footer, on any page
        Assert.DoesNotContain('\u2014', page);                                              // house style: no em dashes
    }

    [Fact]
    public async Task The_check_page_lists_every_scam_sign_it_looks_for()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/check"));

        Assert.NotEmpty(ScamDetector.Signs);
        foreach (var sign in ScamDetector.Signs) Assert.Contains(sign, page);
    }

    [Fact]
    public async Task The_blog_and_status_pages_explain_themselves_before_any_data_loads()
    {
        // Also while the blog's CMS is out of reach, as it is here (#152): the page answers 503 but still explains itself.
        Assert.Contains("How the articles are written", await (await _app.Http.GetAsync("/blog")).Content.ReadAsStringAsync());
        Assert.Contains("What this page shows", await _app.Http.GetStringAsync("/status"));
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
