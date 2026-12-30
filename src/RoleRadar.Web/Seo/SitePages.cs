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
        "The UK tech job market counted per role, not per advert: skills in demand, what each skill adds to pay, and salaries by region and level.",
        Image: "/og/insights.png");

    public static readonly SitePage Advertisers = new("/advertisers", "Advertiser report cards for UK tech jobs · Role Radar",
        "Report cards for UK tech recruiters and employers: how often each re-posts a job as new, how many agencies chase the same role, and hidden pay.",
        Image: "/og/advertisers.png");

    public static readonly SitePage Check = new("/check", "Check an advert · Role Radar",
        "Paste a job advert from LinkedIn, Indeed or an email to check it for common UK job-scam signs and find the same role among the adverts Ping tracks.",
        Image: "/og/check.png");

    public static readonly SitePage Cv = new("/cv", "Free CV checker for UK tech jobs, no sign-up · Role Radar",
        "Free CV checker for UK tech jobs: see what a parser reads, which skills live adverts ask for, and get a graded report. No sign-up, nothing stored.");

    public static readonly SitePage About = new("/about", "How it works · Role Radar",
        "How Role Radar works: where its UK tech adverts come from, how it decides two adverts are one job, and how each role's signal score is worked out.",
        Image: "/og/about.png");

    public static readonly SitePage ApiDocs = new("/api-docs", "Free UK tech jobs API and RSS feeds · Role Radar",
        "A free, read-only JSON API and RSS feeds for UK tech roles, market numbers and daily history. No key needed, 60 requests a minute, OpenAPI included.",
        Image: "/og/api-docs.png");

    public static readonly SitePage Blog = new("/blog", "Articles on the UK tech job market · Role Radar",
        "Articles on the UK tech job market from Role Radar's own data: ghost jobs, reposted adverts, hidden pay, IR35 contracts and visa sponsors.",
        Image: "/og/blog.png");

    public static readonly SitePage Status = new("/status", "Data freshness and service status · Role Radar",
        "What Role Radar is doing behind the scenes: which job boards it reads, when it last fetched UK tech adverts, and how fresh its market analysis is.");

    // Trust pages (#136): at the paths search tools and quality raters look for.
    public static readonly SitePage Contact = new("/contact", "Contact Role Radar: corrections, bugs and questions",
        "How to reach Role Radar about a wrong role, an advertiser report card, an article correction or a bug, and what the site can't help with.");

    public static readonly SitePage Privacy = new("/privacy", "Privacy policy · Role Radar",
        "No accounts or advertising, and Google Analytics only if you accept. What the server sees, how place searches are cut to a district, what stays in your browser.");

    public static readonly SitePage Cookies = new("/cookies", "Cookie policy · Role Radar",
        "The cookies Role Radar sets, what each is for and how long it lasts, and how to turn Google Analytics on or off. Its cookies are set only if you accept.");

    public static readonly SitePage Terms = new("/terms", "Terms of use · Role Radar",
        "Role Radar's terms: a free site run by Scentro that summarises UK tech job adverts, with automated estimates that are information, not advice.");

    public static readonly SitePage Methodology = new("/methodology", "Methodology and editorial policy · Role Radar",
        "Where Role Radar's UK tech job data comes from, what it can't tell you, and how its articles are sourced, checked and corrected.");

    public static readonly SitePage Disclosure = new("/disclosure", "Advertising and affiliate disclosure · Role Radar",
        "Role Radar carries no advertising, affiliate links or paid placements, and takes no money from Reed, recruiters or the employers it covers.");

    public static readonly SitePage Applied = new("/applied", "Your applications · Role Radar",
        "Track the UK tech roles you've applied to, with a warning when another advertiser lists the same job as new. Saved only in this browser.",
        Crawl: false);

    public static readonly SitePage Searches = new("/searches", "Your saved searches · Role Radar",
        "Your saved UK tech job searches, with the roles that are new since you last opened each one. Saved only in this browser, never on a server.",
        Crawl: false);

    public static readonly SitePage Profile = new("/profile", "What you're looking for · Role Radar",
        "Describe the UK tech role you want: skills, level, pay, place and working pattern, and see how well each role matches. Saved only in this browser.",
        Crawl: false);

    public static readonly IReadOnlyList<SitePage> All = [Home, Insights, Advertisers, Check, Cv, About, ApiDocs, Blog, Status, Contact, Privacy, Cookies, Terms, Methodology, Disclosure, Applied, Searches, Profile];
}
