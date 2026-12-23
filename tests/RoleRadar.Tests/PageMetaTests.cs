using System.Text.Json;
using System.Text.RegularExpressions;
using RoleRadar.Core;
using RoleRadar.Web;

using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#126: each page's head (description, canonical, share tags, JSON-LD), from one shared component and one list of page copy.</summary>
public class PageMetaTests
{
    private static readonly Uri Site = new("https://roleradar.uk/");

    [Fact]
    public void Every_listed_page_has_a_description_search_results_show_whole()
    {
        foreach (var page in SitePages.All)
            Assert.InRange(page.Description.Length, PageDescription.Shortest, PageDescription.Longest);
        Assert.Equal(SitePages.All.Count, SitePages.All.Select(p => p.Path).Distinct().Count());
        Assert.Equal(SitePages.All.Count, SitePages.All.Select(p => p.Description).Distinct().Count());
    }

    /// <summary>A blog post or category page (#152): Polaris writes its head (PolarisHead), from what the editor set.</summary>
    private static bool HeadFromPolaris(string razor) => razor.Contains("<PolarisPost ") || razor.Contains("<PolarisPostList ");

    [Fact]
    public void Every_page_sets_its_head_through_PageMeta()
    {
        var pages = Directory.GetFiles(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "Components"), "*.razor", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("@page \""))
            .ToList();
        Assert.NotEmpty(pages);
        foreach (var file in pages)
        {
            var razor = File.ReadAllText(file);
            Assert.True(razor.Contains("<PageMeta ") ^ HeadFromPolaris(razor), $"{Path.GetFileName(file)} needs exactly one of <PageMeta> or a Polaris page component");
            Assert.False(razor.Contains("<PageTitle>"), $"{Path.GetFileName(file)} sets <PageTitle> itself; PageMeta sets it with the share tags");
        }
        // The one site-wide description is gone: each page states its own.
        Assert.DoesNotContain("name=\"description\"", File.ReadAllText(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "Components", "App.razor")));
    }

    [Fact]
    public void Every_listed_page_is_a_real_route()
    {
        var routes = Directory.GetFiles(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "Components"), "*.razor", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "@page \"([^\"]+)\"").Select(m => m.Groups[1].Value))
            .ToHashSet();
        foreach (var page in SitePages.All) Assert.Contains(page.Path, routes);
    }

    [Theory]
    [InlineData("/", "https://roleradar.uk/")]
    [InlineData("/insights", "https://roleradar.uk/insights")]
    [InlineData("roles/reed-1", "https://roleradar.uk/roles/reed-1")]
    public void A_canonical_is_the_public_address_and_the_path_only(string path, string canonical) =>
        Assert.Equal(canonical, SiteAddress.Canonical(Site, path));

    [Theory]
    [InlineData("https://roleradar.uk", "https://roleradar.uk/")]
    [InlineData("https://roleradar.uk/", "https://roleradar.uk/")]
    [InlineData(null, "http://localhost:5000/")]               // not configured: the request's own address
    [InlineData("http://roleradar.uk", "http://localhost:5000/")]   // only an https address counts
    [InlineData("not a url", "http://localhost:5000/")]
    public void The_site_root_is_the_configured_https_address_or_else_the_request(string? configured, string root) =>
        Assert.Equal(root, SiteAddress.Root(configured, new Uri("http://localhost:5000/")).AbsoluteUri);

    [Fact]
    public void A_role_is_described_from_its_own_data()
    {
        var role = Role(Listing(title: "Senior .NET Developer", location: "Leeds", min: 60_000, max: 70_000), Listing(title: "Senior .NET Developer", company: "Other Agency", location: "Leeds"));

        var text = PageDescription.ForRole(role);

        Assert.StartsWith("Senior .NET Developer in Leeds: £60,000–£70,000/year (inferred).", text);
        Assert.Contains("2 adverts from 2 advertisers merged into one role", text);
        Assert.Contains("signal score 70/100", text);
        Assert.InRange(text.Length, PageDescription.Shortest, PageDescription.Longest);
    }

    [Fact]
    public void A_short_role_description_is_topped_up_and_a_long_one_cut_on_a_word()
    {
        var shortOne = PageDescription.ForRole(Role(Listing(title: "Dev", location: "Ely", min: null, max: null)));
        Assert.InRange(shortOne.Length, PageDescription.Shortest, PageDescription.Longest);
        Assert.Contains("1 advert from 1 advertiser", shortOne);

        var longOne = PageDescription.ForRole(Role(Listing(title: string.Join(" ", Enumerable.Repeat("Principal Platform Engineer", 8)), location: "London")));
        Assert.InRange(longOne.Length, PageDescription.Shortest, PageDescription.Longest);
        Assert.EndsWith("…", longOne);
    }

    [Theory]
    [InlineData("Short.", "Short. Plus more words to reach the floor of one hundred and ten characters so it reads as a whole sentence here.")]
    public void Fit_tops_up_below_the_floor(string text, string expected) =>
        Assert.Equal(expected, PageDescription.Fit(text, "Plus more words to reach the floor of one hundred and ten characters so it reads as a whole sentence here."));

    [Fact]
    public void Fit_cuts_at_a_word_boundary_and_marks_the_cut()
    {
        var fitted = PageDescription.Fit(string.Join(" ", Enumerable.Repeat("word", 60)));
        Assert.True(fitted.Length <= PageDescription.Longest);
        Assert.EndsWith("word…", fitted);
    }

    [Fact]
    public void The_share_card_the_tags_point_at_is_a_1200_by_630_png()
    {
        // This test host runs from bin without wwwroot, so it serves no static file; serving is checked on the live site.
        var path = Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "wwwroot", RoleRadar.Web.Components.Shared.PageMeta.ImagePath.TrimStart('/'));
        var png = File.ReadAllBytes(path);

        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);
        Assert.Equal(1200, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)));
        Assert.Equal(630, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
        Assert.InRange(png.Length, 1, 300_000);   // small enough for every network's preview
    }

    [Fact]
    public void The_site_wide_structured_data_names_the_organisation_and_the_website()
    {
        var tag = StructuredData.SiteScript(Site);
        Assert.StartsWith("<script type=\"application/ld+json\">", tag);
        Assert.EndsWith("</script>", tag);

        var json = tag["<script type=\"application/ld+json\">".Length..^"</script>".Length];
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("https://schema.org", doc.RootElement.GetProperty("@context").GetString());
        var types = doc.RootElement.GetProperty("@graph").EnumerateArray().Select(n => n.GetProperty("@type").GetString()).ToList();
        Assert.Equal(["Organization", "WebSite"], types);
        Assert.Contains("\"url\":\"https://roleradar.uk/\"", json);
        Assert.DoesNotContain("<", json);   // nothing in the data can close the script tag
    }
}

/// <summary>#126: the head the real app renders, on a static page, an interactive page and the not-found page.</summary>
public sealed class RenderedPageMetaTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-meta-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string>
        {
            ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}",
            ["RoleRadar:PublicUrl"] = "https://roleradar.uk",
        });

    private async Task<string> HeadOf(string path)
    {
        var page = await _app.Http.GetStringAsync(path);
        return page[..page.IndexOf("</head>", StringComparison.Ordinal)];
    }

    private static string? Meta(string head, string attribute, string name) =>
        Regex.Match(head, $"<meta {attribute}=\"{Regex.Escape(name)}\" content=\"([^\"]*)\"") is { Success: true } m
            ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value) : null;

    [Theory]
    [InlineData("/about", "/about")]                       // static page
    [InlineData("/about?utm_source=x", "/about")]          // the query never reaches the canonical
    [InlineData("/check", "/check")]                       // interactive page
    public async Task A_page_has_its_own_description_a_canonical_and_share_tags(string path, string canonical)
    {
        var head = await HeadOf(path);
        var page = SitePages.All.Single(p => p.Path == canonical);

        Assert.Single(Regex.Matches(head, "<meta name=\"description\""));
        Assert.Equal(page.Description, Meta(head, "name", "description"));
        Assert.Contains($"<link rel=\"canonical\" href=\"https://roleradar.uk{canonical}\"", head);
        Assert.Equal(page.Description, Meta(head, "property", "og:description"));
        Assert.Equal(page.Title, Meta(head, "property", "og:title"));
        Assert.Equal($"https://roleradar.uk{canonical}", Meta(head, "property", "og:url"));
        // The page's own share card when it has one, otherwise the site's (#138).
        Assert.Equal($"https://roleradar.uk{page.Image ?? "/og-image.png"}", Meta(head, "property", "og:image"));
        Assert.Equal("summary_large_image", Meta(head, "name", "twitter:card"));
        // The site's Organization + WebSite script, plus /about's FAQPage (#138).
        Assert.Equal(page == SitePages.About ? 2 : 1, Regex.Matches(head, "application/ld\\+json").Count);
        Assert.Null(Meta(head, "name", "robots"));
    }

    [Fact]
    public async Task The_not_found_page_is_kept_out_of_the_index()
    {
        var head = await HeadOf("/not-found");

        Assert.Equal("noindex", Meta(head, "name", "robots"));
        Assert.DoesNotContain("rel=\"canonical\"", head);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
