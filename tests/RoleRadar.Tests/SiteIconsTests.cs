using System.Buffers.Binary;
using System.Text.Json;
using RoleRadar.Core;
using RoleRadar.Web;
using RoleRadar.Web.Components.Shared;

using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#138: icons, manifest, share cards and the FAQ. Static files are checked as files: the test app serves none.</summary>
public class SiteIconsTests
{
    private static string WwwRoot(string path) => Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "wwwroot", path.TrimStart('/'));

    private static (int Width, int Height) PngSize(string path)
    {
        var bytes = File.ReadAllBytes(WwwRoot(path));
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], bytes[..4]);
        return (BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
    }

    [Fact]
    public void The_icon_svg_is_Pings_face_as_drawn_by_PingArt()
    {
        var drawn = PingArt.FaceSvg(64).Replace("\n", "").Replace("        ", "").Replace(" aria-hidden=\"true\"", "");
        Assert.Equal(drawn, File.ReadAllText(WwwRoot("icon.svg")).Trim());
    }

    [Fact]
    public void Favicon_touch_icon_and_manifest_icons_exist_at_their_sizes()
    {
        var ico = File.ReadAllBytes(WwwRoot("favicon.ico"));
        Assert.Equal([0, 0, 1, 0], ico[..4]);                                   // an icon file
        Assert.Equal(2, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4)));  // 16 and 32 px
        Assert.Equal((180, 180), PngSize("apple-touch-icon.png"));
        Assert.Equal((192, 192), PngSize("icon-192.png"));
        Assert.Equal((512, 512), PngSize("icon-512.png"));
    }

    [Fact]
    public void The_manifest_names_the_site_and_points_at_real_icons()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(WwwRoot("site.webmanifest")));
        var root = manifest.RootElement;

        Assert.Equal("Role Radar", root.GetProperty("name").GetString());
        Assert.StartsWith("#", root.GetProperty("theme_color").GetString());
        var icons = root.GetProperty("icons").EnumerateArray().ToList();
        Assert.Contains(icons, i => i.GetProperty("sizes").GetString() == "192x192");
        Assert.Contains(icons, i => i.GetProperty("sizes").GetString() == "512x512");
        foreach (var icon in icons) Assert.True(File.Exists(WwwRoot(icon.GetProperty("src").GetString()!)));
    }

    [Fact]
    public void Each_page_share_card_exists_at_1200_by_630()
    {
        var cards = SitePages.All.Where(p => p.Image is not null).ToList();

        Assert.True(cards.Count >= 6);
        foreach (var page in cards) Assert.Equal((1200, 630), PngSize(page.Image!));
    }

    [Fact]
    public void The_faq_structured_data_matches_the_questions_shown()
    {
        const string open = "<script type=\"application/ld+json\">";
        var tag = StructuredData.FaqScript(SiteFaq.All);
        using var doc = JsonDocument.Parse(tag[open.Length..^"</script>".Length]);

        Assert.Equal("FAQPage", doc.RootElement.GetProperty("@type").GetString());
        var questions = doc.RootElement.GetProperty("mainEntity").EnumerateArray().ToList();
        Assert.Equal(SiteFaq.All.Count, questions.Count);
        Assert.Equal(SiteFaq.All[0].Question, questions[0].GetProperty("name").GetString());
        Assert.Equal(SiteFaq.All[0].Answer, questions[0].GetProperty("acceptedAnswer").GetProperty("text").GetString());
        Assert.DoesNotContain(SiteFaq.All, f => $"{f.Question}{f.Answer}".Contains('\u2014'));
    }
}

/// <summary>#138: the head links and FAQ as the real app serves them.</summary>
public sealed class ServedSiteIconsTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-icons-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string>
        {
            ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}",
            ["RoleRadar:PublicUrl"] = "https://roleradar.uk",
        });

    [Fact]
    public async Task Every_page_links_its_icons_manifest_and_feed()
    {
        var page = await _app.Http.GetStringAsync("/about");
        var head = page[..page.IndexOf("</head>", StringComparison.Ordinal)];

        Assert.Contains("<link rel=\"icon\" href=\"/favicon.ico\" sizes=\"32x32\"", head);
        Assert.Contains("<link rel=\"icon\" href=\"/icon.svg\" type=\"image/svg+xml\"", head);
        Assert.Contains("<link rel=\"apple-touch-icon\" href=\"/apple-touch-icon.png\"", head);
        Assert.Contains("<link rel=\"manifest\" href=\"/site.webmanifest\"", head);
        Assert.Contains("<link rel=\"alternate\" type=\"application/rss+xml\"", head);
    }

    [Fact]
    public async Task A_page_with_its_own_card_shares_it_and_the_about_page_shows_its_faq()
    {
        var about = System.Net.WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/about"));

        Assert.Contains("<meta property=\"og:image\" content=\"https://roleradar.uk/og/about.png\"", about);
        Assert.Contains("<meta property=\"og:image:width\" content=\"1200\"", about);
        Assert.Contains("\"@type\":\"FAQPage\"", about);
        foreach (var f in SiteFaq.All) Assert.Contains(f.Question, about);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
