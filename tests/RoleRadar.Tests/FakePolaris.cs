using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Polaris.Cms.Blazor;

namespace RoleRadar.Tests;

/// <summary>
/// A stand-in for the Polaris server (#152) on a free local port: the read API Polaris.Cms.Blazor calls, with the
/// shapes it reads, and a /studio page with Polaris's own Content-Security-Policy. It answers only with the content key,
/// as the real server does, so a page that shows posts proves the key was sent.
/// </summary>
public sealed class FakePolaris : IAsyncDisposable
{
    public const string ContentKey = "test-content-key";
    public const string StudioPolicy = "default-src 'self'; script-src 'self' 'unsafe-inline'";
    public static readonly DateTimeOffset Updated = new(2027, 1, 4, 8, 40, 0, TimeSpan.Zero);

    private readonly WebApplication _app;

    private FakePolaris(WebApplication app) => _app = app;

    public string Url => _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();

    public static readonly PostSummary First = Summary("is-january-a-good-time-to-apply-for-jobs", "Is January a good time to apply for jobs?");

    public static async Task<FakePolaris> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();

        var api = app.MapGroup("/api/content").AddEndpointFilter(async (context, next) =>
            context.HttpContext.Request.Headers["X-Polaris-Key"] == ContentKey ? await next(context) : Results.Unauthorized());
        api.MapGet("/site", () => Results.Json(Site));
        api.MapGet("/posts", () => Results.Json(new PostPage([First], 1, 1, 1, "", "", "Articles", "", [], Seo("Articles", "/blog"))));
        api.MapGet("/post", (string slug) => slug == First.Slug ? Results.Json(Full(First)) : Results.NotFound());
        api.MapGet("/resolve", () => Results.Json(new { status = 404, location = "" }));
        app.MapGet("/studio", (HttpContext http) =>
        {
            http.Response.Headers.ContentSecurityPolicy = StudioPolicy;
            return Results.Content("<!doctype html><title>Polaris</title><h1>Studio</h1>", "text/html");
        });

        await app.StartAsync();
        return new FakePolaris(app);
    }

    private static readonly SiteLanguage English = new(
        "en", "English", "en-GB", "/blog", "/blog/category", "https://roleradar.uk/blog", "https://roleradar.uk/blog/rss.xml",
        new Dictionary<string, string> { ["blog"] = "Articles" },
        [new SiteCategory("job-hunting", "Job hunting", "", "/blog/category/job-hunting")]);

    private static readonly SiteInfo Site = new("Role Radar", "https://roleradar.uk", false, [English]);

    private static SeoData Seo(string title, string path) =>
        new($"{title} | Role Radar", "A post about the UK tech job market.", $"https://roleradar.uk{path}", "index, follow", "", "", "article", [],
            """{"@context":"https://schema.org","@type":"BlogPosting","headline":"Is January a good time to apply for jobs?"}""");

    private static PostSummary Summary(string slug, string title) => new()
    {
        Id = 1, Lang = "en", Slug = slug, Url = $"/blog/{slug}", Title = title, Excerpt = "What January's adverts say about hiring.",
        Category = new CategoryLink("job-hunting", "Job hunting", "/blog/category/job-hunting"), Tags = [], Author = "Role Radar",
        Image = "", ImageAlt = "", ImageSet = "", ReadingMinutes = 4, IsHighlighted = false,
        PublishedAt = Updated, UpdatedAt = Updated, DateText = "4 January 2027", UpdatedText = "",
    };

    private static Post Full(PostSummary s) => new()
    {
        Id = s.Id, Lang = s.Lang, Slug = s.Slug, Url = $"https://roleradar.uk{s.Url}", Title = s.Title, Excerpt = s.Excerpt,
        Category = s.Category, Tags = s.Tags, Author = s.Author, Image = s.Image, ImageAlt = s.ImageAlt, ImageSet = s.ImageSet,
        ReadingMinutes = s.ReadingMinutes, IsHighlighted = s.IsHighlighted, PublishedAt = s.PublishedAt, UpdatedAt = s.UpdatedAt,
        DateText = s.DateText, UpdatedText = s.UpdatedText,
        ImageWidth = null, ImageHeight = null, AuthorBio = "", Summary = ["Hiring picks up after the first week."],
        Html = "<p>Adverts return in the second week of January.</p>", Headings = [], ShowContents = false, MarkdownUrl = "",
        Translations = [], Related = [], Older = null, Newer = null, Seo = Seo(s.Title, s.Url),
    };

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
