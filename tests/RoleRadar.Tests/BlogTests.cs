using RoleRadar.Core;
using RoleRadar.Web;

using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#132: blog posts as Markdown with front matter, the writing rules every post must pass, and what is published when.</summary>
public class BlogTests
{
    /// <summary>A post that passes every rule; tests change one thing at a time.</summary>
    internal static string Post(
        string title = "Why do companies repost jobs? What the data shows",
        string description = "Why do companies repost jobs? Role Radar tracked UK tech adverts to see who reposts, how often, and what a repost tells you before you apply.",
        string keyword = "why do companies repost jobs",
        string published = "2027-01-20T20:30:00+00:00",
        string role = "support",
        string? pillar = "how-to-spot-a-ghost-job",
        string image = "/blog/why-do-companies-repost-jobs/featured.webp",
        string body = """
            Why do companies repost jobs so often? Some reposts are real roles that are hard to fill; others are adverts kept up for show.

            ## Why do companies repost jobs at all

            ![Reposts per advertiser](/blog/why-do-companies-repost-jobs/reposts.webp)

            Most reposts come from a small group of advertisers.

            ## What a repost tells you

            ![Repost counts by category](/blog/why-do-companies-repost-jobs/categories.webp)

            ![A role page showing its repost history](/blog/why-do-companies-repost-jobs/role.webp)

            Check the role's history before you apply.
            """) =>
        $"""
        ---
        title: {title}
        description: {description}
        keyword: {keyword}
        published: {published}
        role: {role}
        {(pillar is null ? "" : $"pillar: {pillar}")}
        image: {image}
        imageAlt: A chart of how often UK tech adverts are reposted
        ---
        {body}
        """;

    private static BlogPost Parse(string text, string slug = "why-do-companies-repost-jobs")
    {
        var (post, error) = BlogPost.Parse(slug, text);
        Assert.Null(error);
        return post!;
    }

    private static IReadOnlyList<string> Problems(BlogPost post, params string[] otherPillars) =>
        BlogRules.Check(post, [.. otherPillars.Select(s => (s, BlogRole.Pillar)), ("how-to-spot-a-ghost-job", BlogRole.Pillar)], _ => true);

    [Fact]
    public void Front_matter_and_body_are_read()
    {
        var post = Parse(Post());

        Assert.Equal("why-do-companies-repost-jobs", post.Slug);
        Assert.Equal("Why do companies repost jobs? What the data shows", post.Title);
        Assert.Equal("why do companies repost jobs", post.Keyword);
        Assert.Equal(new DateTimeOffset(2027, 1, 20, 20, 30, 0, TimeSpan.Zero), post.Published);
        Assert.Null(post.Updated);
        Assert.Equal(BlogRole.Support, post.Role);
        Assert.Equal("how-to-spot-a-ghost-job", post.Pillar);
        Assert.StartsWith("Why do companies repost jobs so often?", post.Body.TrimStart());
    }

    [Theory]
    [InlineData("no front matter at all")]
    [InlineData("---\ntitle: x\n")]                                        // never closed
    public void A_file_without_front_matter_is_refused(string text) =>
        Assert.NotNull(BlogPost.Parse("x", text).Error);

    [Fact]
    public void A_missing_field_or_a_date_without_an_offset_is_refused()
    {
        Assert.Contains("keyword", BlogPost.Parse("x", Post().Replace("keyword: why do companies repost jobs\n", "")).Error);
        Assert.Contains("published", BlogPost.Parse("x", Post(published: "2027-01-20T20:30:00")).Error);
        Assert.Contains("role", BlogPost.Parse("x", Post(role: "essay")).Error);
    }

    [Fact]
    public void The_sample_post_passes_every_rule() => Assert.Empty(Problems(Parse(Post())));

    [Theory]
    [InlineData("description", "Too short to be useful.")]
    [InlineData("title", "Reposting explained")]                               // keyword words missing
    [InlineData("emdash", "")]
    [InlineData("h1", "")]
    [InlineData("first paragraph", "")]
    [InlineData("h2", "")]
    [InlineData("pillar", "")]
    [InlineData("image", "")]
    public void Each_writing_rule_is_enforced(string rule, string value)
    {
        var text = rule switch
        {
            "description" => Post(description: value),
            "title" => Post(title: value),
            "emdash" => Post(body: Post().Split("---")[2].Replace("so often?", "so often \u2014 and why?")),
            "h1" => Post(body: "# A second title\n\n" + Post().Split("---")[2]),
            "first paragraph" => Post(body: Post().Split("---")[2].Replace("Why do companies repost jobs so often?", "Reposting is common.")),
            "h2" => Post(body: Post().Split("---")[2].Replace("## Why do companies repost jobs at all", "## The short answer")),
            "pillar" => Post(pillar: "no-such-pillar"),
            "image" => Post(image: "/blog/why-do-companies-repost-jobs/featured.png"),
            _ => throw new ArgumentOutOfRangeException(nameof(rule)),
        };

        Assert.Contains(Problems(Parse(text)), p => p.Contains(rule, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_slug_carries_the_keyword_and_body_images_are_counted_and_checked()
    {
        Assert.Contains(Problems(Parse(Post(), slug: "reposting")), p => p.Contains("slug"));

        var twoImages = Post().Split("---")[2].Replace("![A role page showing its repost history](/blog/why-do-companies-repost-jobs/role.webp)", "");
        Assert.Contains(Problems(Parse(Post(body: twoImages))), p => p.Contains("body images"));

        var noAlt = Post().Split("---")[2].Replace("![Reposts per advertiser]", "![]");
        Assert.Contains(Problems(Parse(Post(body: noAlt))), p => p.Contains("alt"));

        var missing = BlogRules.Check(Parse(Post()), [("how-to-spot-a-ghost-job", BlogRole.Pillar)], path => !path.EndsWith("role.webp"));
        Assert.Contains(missing, p => p.Contains("role.webp"));
    }

    [Fact]
    public void Only_posts_whose_time_has_come_are_published_newest_first()
    {
        var clock = new MutableClock(new DateTimeOffset(2027, 1, 21, 0, 0, 0, TimeSpan.Zero));
        var library = new BlogLibrary(clock,
        [
            ("how-to-spot-a-ghost-job", Post(keyword: "spot a ghost job", title: "How to spot a ghost job in a UK job advert", role: "pillar", pillar: null, published: "2027-01-18T09:20:00+00:00")),
            ("why-do-companies-repost-jobs", Post()),
            ("are-ghost-jobs-illegal-uk", Post(published: "2027-01-22T13:45:00+00:00")),
        ]);

        Assert.Equal(["why-do-companies-repost-jobs", "how-to-spot-a-ghost-job"], library.Published().Select(p => p.Slug));
        Assert.Null(library.Find("are-ghost-jobs-illegal-uk"));        // scheduled, not yet out
        Assert.NotNull(library.Find("WHY-do-companies-repost-jobs"));

        clock.Now += TimeSpan.FromDays(2);
        Assert.NotNull(library.Find("are-ghost-jobs-illegal-uk"));
    }

    [Fact]
    public void A_post_renders_to_html_without_letting_raw_html_through()
    {
        var library = new BlogLibrary(TimeProvider.System, [("why-do-companies-repost-jobs", Post(body: Post().Split("---")[2] + "\n\n<script>alert(1)</script>\n\n| a | b |\n|---|---|\n| 1 | 2 |\n"))]);

        var html = library.Html(library.All[0]);

        Assert.Contains("<h2", html);
        Assert.Contains("<img src=\"/blog/why-do-companies-repost-jobs/reposts.webp\" alt=\"Reposts per advertiser\"", html);
        Assert.Contains("<table>", html);
        Assert.DoesNotContain("<script>", html);
    }

    [Fact]
    public void Every_post_in_the_repo_passes_the_writing_rules()
    {
        var library = new BlogLibrary(TimeProvider.System);
        var wwwroot = Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "wwwroot");
        var all = library.All.Select(p => (p.Slug, p.Role)).ToList();

        foreach (var post in library.All)
            Assert.Empty(BlogRules.Check(post, all, path => File.Exists(Path.Combine(wwwroot, path.TrimStart('/')))));
        // Each Markdown file in the folder is embedded and parsed: none is silently skipped.
        Assert.Equal(Directory.GetFiles(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "Blog", "Posts"), "*.md").Length, library.All.Count);
    }

    [Fact]
    public void Posts_join_the_sitemap_and_llms_txt_once_published()
    {
        var site = new Uri("https://roleradar.uk/");
        var post = Parse(Post());

        var sitemap = CrawlFiles.Sitemap(site, SitePages.All, [], [post]).ToString();
        Assert.Contains("<loc>https://roleradar.uk/blog</loc>", sitemap);
        Assert.Contains("<loc>https://roleradar.uk/blog/why-do-companies-repost-jobs</loc>", sitemap);
        Assert.Contains("<lastmod>2027-01-20</lastmod>", sitemap);

        var llms = CrawlFiles.LlmsTxt(site, SitePages.All, Categories.All, [post]);
        Assert.Contains("## Articles", llms);
        Assert.Contains("- [Why do companies repost jobs? What the data shows](https://roleradar.uk/blog/why-do-companies-repost-jobs): ", llms);
        Assert.DoesNotContain("## Articles", CrawlFiles.LlmsTxt(site, SitePages.All, Categories.All, []));
    }

    [Fact]
    public void An_article_carries_BlogPosting_structured_data()
    {
        var post = Parse(Post());

        var tag = StructuredData.ArticleScript(new Uri("https://roleradar.uk/"), post);

        const string open = "<script type=\"application/ld+json\">";
        Assert.StartsWith(open, tag);
        using var doc = System.Text.Json.JsonDocument.Parse(tag[open.Length..^"</script>".Length]);
        string? Value(string name) => doc.RootElement.GetProperty(name).GetString();
        Assert.Equal("BlogPosting", Value("@type"));
        Assert.Equal("Why do companies repost jobs? What the data shows", Value("headline"));
        Assert.Equal("2027-01-20T20:30:00+00:00", Value("datePublished"));   // written escaped (\u002B), read back as +
        Assert.Equal("https://roleradar.uk/blog/why-do-companies-repost-jobs", Value("mainEntityOfPage"));
        Assert.Equal("https://roleradar.uk/blog/why-do-companies-repost-jobs/featured.webp", Value("image"));
        Assert.DoesNotContain("<", tag[open.Length..^"</script>".Length]);
    }
}

/// <summary>#132: the blog pages as the real app serves them.</summary>
public sealed class ServedBlogTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-blog-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string>
        {
            ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}",
            ["RoleRadar:PublicUrl"] = "https://roleradar.uk",
        });

    [Fact]
    public async Task The_blog_index_is_served_with_its_own_head_and_is_linked_from_the_footer()
    {
        var page = await _app.Http.GetStringAsync("/blog");
        var head = page[..page.IndexOf("</head>", StringComparison.Ordinal)];

        Assert.Contains("<link rel=\"canonical\" href=\"https://roleradar.uk/blog\"", head);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(SitePages.Blog.Description).Replace("&#39;", "&#x27;"), head);
        Assert.Contains("<a href=\"/blog\">Articles</a>", page);
    }

    [Fact]
    public void The_app_serves_the_posts_in_the_repo_not_an_empty_list()
    {
        var served = (BlogLibrary)_app.Services.GetService(typeof(BlogLibrary))!;

        Assert.Equal(new BlogLibrary(TimeProvider.System).All.Select(p => p.Slug), served.All.Select(p => p.Slug));
        Assert.Equal(Directory.GetFiles(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "Blog", "Posts"), "*.md").Length, served.All.Count);
    }

    [Theory]
    [InlineData("/blog/no-such-post")]
    public async Task An_unknown_or_unpublished_post_is_a_404(string path)
    {
        using var response = await _app.Http.GetAsync(path);

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("noindex", await response.Content.ReadAsStringAsync());
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
