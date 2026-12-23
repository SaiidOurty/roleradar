namespace RoleRadar.Core;

/// <summary>
/// A published blog article as the crawl files list it (#152). The articles themselves live in Polaris CMS; the site
/// reads them through Polaris.Cms.Blazor and hands this plain record to <see cref="CrawlFiles"/>.
/// </summary>
/// <param name="Path">The article's address on this site, for example /blog/how-to-spot-a-ghost-job.</param>
/// <param name="Modified">When it last changed, for the sitemap's lastmod.</param>
public sealed record Article(string Path, string Title, string Description, DateTimeOffset Modified);
