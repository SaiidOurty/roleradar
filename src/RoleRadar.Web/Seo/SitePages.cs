using RoleRadar.Core;

namespace RoleRadar.Web;

/// <summary>
/// The site's fixed pages, the one place their titles and descriptions are written. Pages pass theirs to
/// <c>&lt;PageMeta&gt;</c>. Titles are <see cref="TitleText.Shortest"/>–<see cref="TitleText.Longest"/> characters (#134); descriptions are <see cref="PageDescription.Shortest"/>–<see cref="PageDescription.Longest"/> characters.
/// </summary>
public static class SitePages
{
    public static readonly SitePage Home = new("/", "Role Radar · one real role, not six adverts",
        "Role Radar groups duplicate agency adverts into one real role, flags reposted ghost jobs and estimates hidden pay for UK tech roles.");

    public static readonly SitePage Insights = new("/insights", "Market insights · Role Radar",
        "The UK tech job market counted per role, not per advert: skills in demand, what each skill adds to pay, and salaries by region and level.");

    public static readonly SitePage Advertisers = new("/advertisers", "Advertiser report cards for UK tech jobs · Role Radar",
        "Report cards for UK tech recruiters and employers: how often each re-posts a job as new, how many agencies chase the same role, and hidden pay.");

    public static readonly SitePage Check = new("/check", "Check an advert · Role Radar",
        "Paste a job advert from LinkedIn, Indeed or an email to check it for common UK job-scam signs and find the same role among the adverts Ping tracks.");

    public static readonly SitePage About = new("/about", "How it works · Role Radar",
        "How Role Radar works: where its UK tech adverts come from, how it decides two adverts are one job, and how each role's signal score is worked out.");

    public static readonly SitePage ApiDocs = new("/api-docs", "Free UK tech jobs API and RSS feeds · Role Radar",
        "A free, read-only JSON API and RSS feeds for UK tech roles, market numbers and daily history. No key needed, 60 requests a minute, OpenAPI included.");

    public static readonly SitePage Blog = new("/blog", "Articles on the UK tech job market · Role Radar",
        "Articles on the UK tech job market from Role Radar's own data: ghost jobs, reposted adverts, hidden pay, IR35 contracts and visa sponsors.");

    public static readonly SitePage Status = new("/status", "Data freshness and service status · Role Radar",
        "What Role Radar is doing behind the scenes: which job boards it reads, when it last fetched UK tech adverts, and how fresh its market analysis is.");

    public static readonly SitePage Applied = new("/applied", "Your applications · Role Radar",
        "Track the UK tech roles you've applied to, with a warning when another advertiser lists the same job as new. Saved only in this browser.",
        Crawl: false);

    public static readonly SitePage Searches = new("/searches", "Your saved searches · Role Radar",
        "Your saved UK tech job searches, with the roles that are new since you last opened each one. Saved only in this browser, never on a server.",
        Crawl: false);

    public static readonly IReadOnlyList<SitePage> All = [Home, Insights, Advertisers, Check, About, ApiDocs, Blog, Status, Applied, Searches];
}
