using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace RoleRadar.Core;

/// <summary>
/// The files crawlers and AI assistants read at the site root (#128): robots.txt, sitemap.xml and llms.txt. Built from
/// the fixed pages and the live roles on every request, so none of them goes stale.
/// </summary>
public static class CrawlFiles
{
    private static readonly XNamespace SitemapNs = "http://www.sitemaps.org/schemas/sitemap/0.9";

    /// <summary>Paths with nothing to index: the API, Blazor's live connection, the basemap's byte ranges, the health check, the CMS admin.</summary>
    private static readonly string[] NotForCrawlers = ["/api/", "/_blazor", "/map/", "/health", "/studio"];

    public static string Robots(Uri root, IEnumerable<SitePage> pages)
    {
        var text = new StringBuilder("User-agent: *\nAllow: /\n");
        foreach (var path in NotForCrawlers.Concat(pages.Where(p => !p.Crawl).Select(p => p.Path)))
            text.Append("Disallow: ").Append(path).Append('\n');
        return text.Append('\n').Append("Sitemap: ").Append(Url(root, "/sitemap.xml")).Append('\n').ToString();
    }

    /// <summary>The crawlable fixed pages, the indexed job type pages, then every live role with the day it was last seen.</summary>
    /// <param name="articles">Published blog articles only, from Polaris CMS (#152).</param>
    /// <param name="jobPages">Paths of the /jobs type and town pages offered to search engines (<see cref="JobPages"/>); noindex ones are left out.</param>
    public static XDocument Sitemap(Uri root, IEnumerable<SitePage> pages, IEnumerable<RoleView> liveRoles, IEnumerable<Article> articles,
        IEnumerable<string>? jobPages = null) =>
        new(new XDeclaration("1.0", "utf-8", null),
            new XElement(SitemapNs + "urlset",
                pages.Where(p => p.Crawl).Select(p => new XElement(SitemapNs + "url", new XElement(SitemapNs + "loc", Url(root, p.Path)))),
                (jobPages ?? []).Select(path => new XElement(SitemapNs + "url", new XElement(SitemapNs + "loc", Url(root, path)))),
                articles.Select(a => new XElement(SitemapNs + "url",
                    new XElement(SitemapNs + "loc", Url(root, a.Path)),
                    new XElement(SitemapNs + "lastmod", Day(a.Modified)))),
                liveRoles.Select(r => new XElement(SitemapNs + "url",
                    new XElement(SitemapNs + "loc", RoleUrl(root, r.Cluster.Key)),
                    new XElement(SitemapNs + "lastmod", Day(r.Cluster.LastSeenAt))))));

    /// <summary>llms.txt (llmstxt.org): a title, a one-line summary, then sections of "- [Title](url): note".</summary>
    public static string LlmsTxt(Uri root, IReadOnlyList<SitePage> pages, IEnumerable<JobCategory> categories, IReadOnlyList<Article> articles)
    {
        var home = pages.First(p => p.Path == "/");
        var text = new StringBuilder()
            .Append("# Role Radar\n\n")
            .Append("> ").Append(home.Description).Append("\n\n")
            .Append("Role Radar reads UK tech job adverts from the Reed API every few hours. It merges the copies that different agencies ")
            .Append("post of the same job into one role, scores each role on how likely it is to be real and open, and estimates pay where ")
            .Append("the advert hides it. It is free, with no sign-up, and keeps nothing about visitors on the server.\n\n")
            .Append("## Pages\n\n");
        foreach (var page in pages.Where(p => p.Crawl))
            text.Append(Link(page.Title, Url(root, page.Path), page.Description));

        if (articles.Count > 0)
        {
            text.Append("\n## Articles\n\n");
            foreach (var article in articles) text.Append(Link(article.Title, Url(root, article.Path), article.Description));
        }

        text.Append("\n## Roles by category\n\n");
        foreach (var category in categories)
            text.Append(Link($"{category.Name} jobs", Url(root, JobPages.TypePath(category.Key)),
                $"Live UK {category.Name} roles, duplicate adverts merged, each with a signal score and pay."));

        return text.Append("\n## Data\n\n")
            .Append(Link("API documentation", Url(root, "/api-docs"), "Free read-only JSON API: roles, market numbers, daily history and categories. No key needed."))
            .Append(Link("OpenAPI description", Url(root, "/openapi/v1.json"), "The API's endpoints and parameters, machine-readable."))
            .Append(Link("RSS feed", Url(root, "/feed.xml"), "The newest roles; it takes the same filters as the roles page and the API."))
            .Append(Link("Sitemap", Url(root, "/sitemap.xml"), "Every page and every live role."))
            .ToString();
    }

    private static string Day(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Link(string title, string url, string note) => $"- [{title}]({url}): {note}\n";

    private static string Url(Uri root, string path) => new Uri(root, path.TrimStart('/')).AbsoluteUri;

    private static string RoleUrl(Uri root, string key) => Url(root, "roles/" + Uri.EscapeDataString(key));
}
