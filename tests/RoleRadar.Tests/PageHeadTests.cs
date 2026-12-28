using Microsoft.Data.Sqlite;

namespace RoleRadar.Tests;

/// <summary>
/// An interactive page's &lt;PageTitle&gt; must reach the page head (#64). With a static head, Blazor logs "Sections cannot
/// connect across render modes" and the title stays as first rendered; so the head takes the page's own render mode.
/// </summary>
public sealed class PageHeadTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-head-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Theory]
    [InlineData("/", true)]          // interactive pages
    [InlineData("/check", true)]
    [InlineData("/applied", true)]
    [InlineData("/about", false)]    // static pages keep a static head
    [InlineData("/insights", false)]
    public async Task The_head_is_interactive_exactly_when_the_page_is(string path, bool interactive)
    {
        var page = await _app.Http.GetStringAsync(path);
        var head = page[..page.IndexOf("</head>", StringComparison.Ordinal)];

        Assert.Equal(interactive, head.Contains("Blazor:{\"type\":\"server\"", StringComparison.Ordinal));
        Assert.Contains("<title>", head);
    }

    [Theory]
    [InlineData("/about")]
    [InlineData("/insights")]
    [InlineData("/advertisers")]
    public async Task A_static_page_opens_no_live_connection_and_still_links_to_saved_searches(string path)
    {
        var page = await _app.Http.GetStringAsync(path);

        // No interactive component anywhere, so no connection to drop ("Rejoining the server") after a deploy.
        Assert.DoesNotContain("Blazor:{\"type\":\"server\"", page);
        Assert.Matches(@"<a href=""/searches""[^>]*>\s*Searches\s*</a>", page);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/searches")]
    public async Task An_interactive_page_has_the_live_saved_searches_link(string path)
    {
        var page = await _app.Http.GetStringAsync(path);
        var nav = page[page.IndexOf("class=\"main-nav\"", StringComparison.Ordinal)..page.IndexOf("</nav>", StringComparison.Ordinal)];

        Assert.Contains("Blazor:{\"type\":\"server\"", nav);   // the nav's link counts new roles once connected
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/about")]
    public async Task The_top_menu_and_the_phone_tab_bar_both_link_to_the_articles(string path)
    {
        // #160: the blog was linked only from the footer, so it looked missing.
        var page = await _app.Http.GetStringAsync(path);
        string Section(string marker)
        {
            var start = page.IndexOf(marker, StringComparison.Ordinal);
            return page[start..page.IndexOf("</nav>", start, StringComparison.Ordinal)];
        }

        Assert.Matches(@"<a href=""/blog""[^>]*>\s*Articles\s*</a>", Section("class=\"main-nav\""));
        // On phones Articles sits in the More panel (owner, 28 Dec): the bar keeps five columns, four links and More.
        var tabs = Section("class=\"tabbar\"");
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(tabs, "<a ").Count);
        Assert.Matches(@"<button[^>]*popovertarget=""more-menu""[^>]*>\s*<svg[\s\S]*?</svg>\s*More\s*</button>", tabs);
        Assert.Matches(@"<a href=""/blog""[^>]*>\s*<svg[\s\S]*?</svg>\s*Articles\s*</a>", Section("id=\"more-menu\""));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/about")]
    public async Task The_top_menu_and_the_phone_tab_bar_both_link_to_the_cv_check(string path)
    {
        // The CV reviewer was linked only from the footer. On phones it takes the Advertisers slot (owner, 28 Dec).
        var page = await _app.Http.GetStringAsync(path);
        string Section(string marker)
        {
            var start = page.IndexOf(marker, StringComparison.Ordinal);
            return page[start..page.IndexOf("</nav>", start, StringComparison.Ordinal)];
        }

        var menu = Section("class=\"main-nav\"");
        Assert.Matches(@"<a href=""/cv""[^>]*>\s*CV check\s*</a>", menu);
        Assert.Matches(@"<a href=""/advertisers""[^>]*>\s*Advertisers\s*</a>", menu);
        var tabs = Section("class=\"tabbar\"");
        Assert.Matches(@"<a href=""/cv""[^>]*>\s*<svg[\s\S]*?</svg>\s*CV\s*</a>", tabs);
        Assert.DoesNotContain("href=\"/advertisers\"", tabs);
        // Seven links fit the header; How it works lives in the footer.
        Assert.Equal(7, System.Text.RegularExpressions.Regex.Matches(menu, "<a ").Count);
        Assert.DoesNotContain("href=\"/about\"", menu);
    }

    [Fact]
    public async Task On_phones_every_page_is_one_tap_away_through_the_tabs_or_the_more_panel()
    {
        var page = await _app.Http.GetStringAsync("/about");
        string Section(string marker)
        {
            var start = page.IndexOf(marker, StringComparison.Ordinal);
            return page[start..page.IndexOf("</nav>", start, StringComparison.Ordinal)];
        }

        var more = Section("id=\"more-menu\"");
        Assert.Contains(" popover", more[..80]);
        var phone = Section("class=\"tabbar\"") + more;
        foreach (var href in new[] { "/", "/insights", "/check", "/cv", "/blog", "/advertisers", "/applied", "/searches", "/profile", "/about" })
            Assert.Contains($"href=\"{href}\"", phone);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
