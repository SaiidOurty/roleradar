using System.Text.RegularExpressions;
using System.Xml.Linq;
using RoleRadar.Core;
using RoleRadar.Web;

using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#128: robots.txt, sitemap.xml and llms.txt, built from the page list and the live roles.</summary>
public class CrawlFilesTests
{
    private static readonly Uri Site = new("https://roleradar.uk/");
    private static readonly XNamespace Ns = "http://www.sitemaps.org/schemas/sitemap/0.9";

    [Fact]
    public void Robots_lets_crawlers_in_keeps_them_off_the_api_and_saved_pages_and_names_the_sitemap()
    {
        var robots = CrawlFiles.Robots(Site, SitePages.All);
        var lines = robots.Split('\n').Select(l => l.TrimEnd('\r')).ToList();

        Assert.Equal("User-agent: *", lines[0]);
        Assert.Contains("Allow: /", lines);
        foreach (var path in new[] { "/api/", "/_blazor", "/map/", "/health", "/applied", "/searches" })
            Assert.Contains("Disallow: " + path, lines);
        Assert.DoesNotContain(lines, l => l is "Disallow: /" or "Disallow: /roles" or "Disallow: /_framework" or "Disallow: /api-docs");
        Assert.Contains("Sitemap: https://roleradar.uk/sitemap.xml", lines);
    }

    [Fact]
    public void The_sitemap_lists_the_crawlable_pages_and_every_live_role()
    {
        var older = Listing(title: "Data Engineer", firstSeenDaysAgo: 9, externalId: "a/b c");
        older.LastSeenAt = Now.AddDays(-2);
        var roles = new[] { Role(Listing(title: "Senior .NET Developer", externalId: "57519228")), Role(older) };
        string RoleUrl(RoleView r) => $"https://roleradar.uk/roles/{Uri.EscapeDataString(r.Cluster.Key)}";

        var sitemap = CrawlFiles.Sitemap(Site, SitePages.All, roles, []);
        var urls = sitemap.Root!.Elements(Ns + "url").ToList();
        var locs = urls.Select(u => (string)u.Element(Ns + "loc")!).ToList();

        Assert.Equal(Ns + "urlset", sitemap.Root.Name);
        Assert.Contains("https://roleradar.uk/", locs);
        Assert.Contains("https://roleradar.uk/insights", locs);
        Assert.DoesNotContain("https://roleradar.uk/applied", locs);    // empty to a crawler
        Assert.DoesNotContain("https://roleradar.uk/searches", locs);
        Assert.All(roles, r => Assert.Contains(RoleUrl(r), locs));   // keys escaped, as the feed links them
        Assert.Equal(SitePages.All.Count(p => p.Crawl) + roles.Length, urls.Count);
        Assert.Equal(locs.Count, locs.Distinct().Count());

        var olderEntry = urls.Single(u => (string)u.Element(Ns + "loc")! == RoleUrl(roles[1]));
        Assert.Equal(Now.AddDays(-2).ToString("yyyy-MM-dd"), (string)olderEntry.Element(Ns + "lastmod")!);
    }

    [Fact]
    public void Llms_txt_follows_the_llmstxt_format_with_absolute_links()
    {
        var text = CrawlFiles.LlmsTxt(Site, SitePages.All, Categories.All, []);
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();

        Assert.Equal("# Role Radar", lines[0]);
        Assert.Equal("> " + SitePages.Home.Description, lines.First(l => l.StartsWith('>')));
        Assert.Contains("## Pages", lines);
        Assert.Contains("## Roles by category", lines);
        Assert.Contains("## Data", lines);

        var links = Regex.Matches(text, @"^- \[([^\]]+)\]\(([^)]+)\): \S", RegexOptions.Multiline);
        Assert.True(links.Count >= SitePages.All.Count(p => p.Crawl) + Categories.All.Count);
        Assert.All(links, l => Assert.StartsWith("https://roleradar.uk/", l.Groups[2].Value));
        Assert.Contains(links, l => l.Groups[2].Value == "https://roleradar.uk/jobs/dotnet");   // round 4, PR 07a: the type page, not the filtered list
        Assert.DoesNotContain(links, l => l.Groups[2].Value.Contains("/applied"));
        Assert.DoesNotContain("—", text);   // house style: no em dashes
    }
}

/// <summary>#128: the three files as the real app serves them, and every link llms.txt lists resolves.</summary>
public sealed class ServedCrawlFilesTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-crawl-{Guid.NewGuid():N}.db");
    private FakePolaris _polaris = null!;
    private RealApp _app = null!;

    /// <summary>With the blog's CMS answering (#152), so the article links in llms.txt are checked too.</summary>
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
    }

    [Theory]
    [InlineData("/robots.txt", "text/plain")]
    [InlineData("/llms.txt", "text/plain")]
    [InlineData("/sitemap.xml", "application/xml")]
    public async Task Each_file_is_served_with_its_type(string path, string type)
    {
        using var response = await _app.Http.GetAsync(path);

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(type, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
    }

    [Fact]
    public async Task The_served_sitemap_is_valid_and_uses_the_public_address()
    {
        var sitemap = XDocument.Parse(await _app.Http.GetStringAsync("/sitemap.xml"));
        var locs = sitemap.Descendants(XNamespace.Get("http://www.sitemaps.org/schemas/sitemap/0.9") + "loc").Select(l => l.Value).ToList();

        Assert.NotEmpty(locs);
        Assert.All(locs, l => Assert.StartsWith("https://roleradar.uk/", l));
    }

    [Fact]
    public async Task Every_link_in_llms_txt_resolves()
    {
        var text = await _app.Http.GetStringAsync("/llms.txt");
        var paths = Regex.Matches(text, @"\]\((https://roleradar\.uk(/[^)]*))\)").Select(m => m.Groups[2].Value).Distinct().ToList();

        Assert.NotEmpty(paths);
        foreach (var path in paths)
        {
            using var response = await _app.Http.GetAsync(path);
            Assert.True(response.IsSuccessStatusCode, $"{path} answered {(int)response.StatusCode}");
        }
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        await _polaris.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
