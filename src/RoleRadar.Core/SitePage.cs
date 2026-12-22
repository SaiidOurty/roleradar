namespace RoleRadar.Core;

/// <summary>A fixed page: its route, its title and the description search results and shares show (#126).</summary>
/// <param name="Crawl">False for pages that only show what this browser saved, which are empty to a crawler: kept out of
/// the sitemap and llms.txt, and disallowed in robots.txt (#128).</param>
public sealed record SitePage(string Path, string Title, string Description, bool Crawl = true);
