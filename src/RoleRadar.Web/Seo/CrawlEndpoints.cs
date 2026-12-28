using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Web;

/// <summary>
/// /robots.txt, /sitemap.xml and /llms.txt (#128): read the options and the snapshot, build with <see cref="CrawlFiles"/>.
/// Also /roles, the folder above every role page, which has no page of its own (#148).
/// </summary>
public static class CrawlEndpoints
{
    private const string Text = "text/plain; charset=utf-8";

    public static void MapRoleRadarCrawlFiles(this WebApplication app)
    {
        app.MapGet("/robots.txt", (HttpContext http, IOptions<RoleRadarOptions> options) =>
                Results.Text(CrawlFiles.Robots(SiteAddress.Root(options.Value, http.Request), SitePages.All), Text))
            .RequireRateLimiting("api").CacheOutput("api").ExcludeFromDescription();

        app.MapGet("/llms.txt", async (HttpContext http, IOptions<RoleRadarOptions> options, BlogArticles articles) =>
                Results.Text(CrawlFiles.LlmsTxt(SiteAddress.Root(options.Value, http.Request), SitePages.All, Categories.All, await articles.PublishedAsync()), Text))
            .RequireRateLimiting("api").CacheOutput("api").ExcludeFromDescription();

        app.MapGet("/sitemap.xml", async (HttpContext http, IOptions<RoleRadarOptions> options, MarketSnapshotService snapshots, BlogArticles articles, JobTypeIndex jobTypes, JobTownIndex jobTowns, CancellationToken ct) =>
            {
                var snapshot = await snapshots.GetAsync(ct);
                var jobPages = (await jobTypes.IndexedAsync(ct)).Order(StringComparer.Ordinal).Select(JobPages.TypePath)
                    .Concat((await jobTowns.IndexedAsync(ct)).Order(StringComparer.Ordinal).Select(JobPages.TownPath))
                    .Concat((await jobTowns.IndexedTypeTownsAsync(ct)).Order(StringComparer.Ordinal).Select(k => k.Split('/')).Select(k => JobPages.TypeTownPath(k[0], k[1])));
                var sitemap = CrawlFiles.Sitemap(SiteAddress.Root(options.Value, http.Request), SitePages.All, snapshot.LiveRoles, await articles.PublishedAsync(), jobPages);
                return Results.Text(sitemap.Declaration + Environment.NewLine + sitemap, "application/xml; charset=utf-8");
            })
            .RequireRateLimiting("api").CacheOutput("api").ExcludeFromDescription();

        // The role list is the home page; routing matches /roles/ here too.
        app.MapGet("/roles", () => Results.Redirect("/", permanent: true)).ExcludeFromDescription();
    }
}
