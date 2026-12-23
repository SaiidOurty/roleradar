using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>#152: the blog runs on Polaris CMS. The real app against a stand-in Polaris server, then with none reachable.</summary>
public sealed class PolarisBlogTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-polaris-{Guid.NewGuid():N}.db");
    private readonly string _downFile = Path.Combine(Path.GetTempPath(), $"roleradar-polaris-down-{Guid.NewGuid():N}.db");
    private FakePolaris _polaris = null!;
    private RealApp _app = null!;
    private RealApp _down = null!;
    private HttpClient _noFollow = null!;

    private static string PostPath => FakePolaris.First.Url;

    public async Task InitializeAsync()
    {
        _polaris = await FakePolaris.StartAsync();
        _app = await RealApp.StartAsync(new Dictionary<string, string>
        {
            ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}",
            ["RoleRadar:PublicUrl"] = "https://roleradar.uk",
            ["Polaris:ServerUrl"] = _polaris.Url,
            ["Polaris:ContentKey"] = FakePolaris.ContentKey,
        });
        _down = await RealApp.StartAsync(new Dictionary<string, string>
        {
            ["ConnectionStrings:RoleRadar"] = $"Data Source={_downFile}",
            ["RoleRadar:PublicUrl"] = "https://roleradar.uk",
            ["Polaris:ServerUrl"] = "http://127.0.0.1:9",   // nothing listens here
        });
        _noFollow = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = _app.Http.BaseAddress };
    }

    [Fact]
    public async Task The_blog_index_keeps_role_radars_head_and_introduction_and_lists_the_posts_from_polaris()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/blog"));

        Assert.Contains("How the articles are written", page);
        Assert.Contains($"href=\"{PostPath}\"", page);
        Assert.Contains(FakePolaris.First.Title, page);
        Assert.Single(Regex.Matches(page, "<link rel=\"canonical\""));
        Assert.Contains("<link rel=\"canonical\" href=\"https://roleradar.uk/blog\"", page);
        Assert.Matches("_content/Polaris\\.Cms\\.Blazor/polaris(\\.[a-z0-9]+)?\\.css", page);   // fingerprinted by MapStaticAssets
    }

    [Fact]
    public async Task A_post_renders_inside_the_site_layout_with_one_head_from_polaris()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync(PostPath));

        Assert.Contains("<p>Adverts return in the second week of January.</p>", page);
        Assert.Contains("footer-legal", page);                                    // the site's own layout around it
        Assert.Single(Regex.Matches(page, "<title>"));
        Assert.Single(Regex.Matches(page, "<link rel=\"canonical\""));
        Assert.Contains($"<link rel=\"canonical\" href=\"https://roleradar.uk{PostPath}\"", page);
        Assert.Contains("\"@type\":\"BlogPosting\"", page);
    }

    [Fact]
    public async Task An_unknown_post_is_the_sites_not_found_page()
    {
        using var response = await _app.Http.GetAsync("/blog/no-such-post");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("footer-legal", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_sites_own_sitemap_and_llms_txt_list_the_posts_alongside_pages_and_roles()
    {
        var sitemap = await _app.Http.GetStringAsync("/sitemap.xml");
        Assert.Contains($"<loc>https://roleradar.uk{PostPath}</loc>", sitemap);
        Assert.Contains("<lastmod>2027-01-04</lastmod>", sitemap);
        Assert.Contains("<loc>https://roleradar.uk/insights</loc>", sitemap);
        Assert.Contains("/roles/", sitemap);

        Assert.Contains($"- [{FakePolaris.First.Title}](https://roleradar.uk{PostPath}): {FakePolaris.First.Excerpt}", await _app.Http.GetStringAsync("/llms.txt"));
    }

    [Fact]
    public async Task The_admin_is_passed_through_with_its_own_security_policy_while_the_site_keeps_its_own()
    {
        using var studio = await _noFollow.GetAsync("/studio");
        Assert.Equal(HttpStatusCode.OK, studio.StatusCode);
        Assert.Contains("<h1>Studio</h1>", await studio.Content.ReadAsStringAsync());
        Assert.Equal(FakePolaris.StudioPolicy, string.Join(" ", studio.Headers.GetValues("Content-Security-Policy")));

        using var home = await _noFollow.GetAsync("/about");
        var site = Assert.Single(home.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("object-src 'none'", site);                     // the site's whole policy, not just Blazor's frame rule
        Assert.Contains("frame-ancestors 'none'", site);
        Assert.DoesNotContain("'unsafe-inline'", Regex.Match(site, "script-src[^;]*").Value);   // the admin's allowance stays there
    }

    [Fact]
    public async Task With_polaris_out_of_reach_the_blog_says_so_and_everything_else_works()
    {
        using var blog = await _down.Http.GetAsync("/blog");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, blog.StatusCode);
        var text = WebUtility.HtmlDecode(await blog.Content.ReadAsStringAsync());
        Assert.Contains("The articles can't be loaded right now", text);
        Assert.Contains("How the articles are written", text);

        Assert.Equal(HttpStatusCode.OK, (await _down.Http.GetAsync("/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _down.Http.GetAsync("/about")).StatusCode);
        var sitemap = await _down.Http.GetStringAsync("/sitemap.xml");                    // pages and roles, no articles
        Assert.Contains("/roles/", sitemap);
        Assert.DoesNotContain("/blog/", sitemap);
    }

    [Theory]
    [InlineData("/blog/a-post", "/blog/a-post")]
    [InlineData("https://roleradar.uk/blog/a-post", "/blog/a-post")]
    public void An_article_keeps_only_its_path_on_this_site(string url, string path) =>
        Assert.Equal(path, BlogArticles.ToArticle(FakePolaris.First with { Url = url }).Path);

    public async Task DisposeAsync()
    {
        _noFollow.Dispose();
        await _app.DisposeAsync();
        await _down.DisposeAsync();
        await _polaris.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var db in new[] { _file, _downFile })
            foreach (var f in new[] { db, db + "-wal", db + "-shm" }) File.Delete(f);
    }
}
