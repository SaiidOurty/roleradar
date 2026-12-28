namespace RoleRadar.Core;

/// <summary>
/// A before-and-after example for an evidence check (round 3, CV3), from a fixed library: made up, never written from
/// the person's own CV, and never by AI. The figures in it are examples, not suggestions.
/// </summary>
public sealed record CvRewrite(string CheckCode, string Before, string After)
{
    public static readonly IReadOnlyList<CvRewrite> Library =
    [
        new("verbs", "Was part of a team that moved our services to the cloud.", "Moved 14 services from our own servers to Azure, with a team of four."),
        new("verbs", "Worked on the checkout page.", "Rebuilt the checkout page in React, cutting abandoned baskets by 8%."),
        new("numbers", "Improved the speed of the website.", "Cut page load time from 4.2 to 1.8 seconds by lazy-loading images and caching API calls."),
        new("numbers", "Mentored junior developers.", "Mentored 3 junior developers; 2 led their first production releases within 6 months."),
        new("duties", "Responsible for maintaining the payments API.", "Kept the payments API at 99.9% uptime for 2 years, cutting incidents from 12 to 3 a quarter."),
        new("duties", "Duties included writing unit tests.", "Raised test coverage on the billing service from 40% to 85%, catching 3 release-blocking bugs."),
        new("recent", "Current role: 2 short bullets. A job from 2015: 7 bullets.", "Current role: 4 to 6 bullets with results. Older jobs: 1 to 3 each, the most relevant first."),
    ];

    /// <summary>The examples for a check, in library order.</summary>
    public static IReadOnlyList<CvRewrite> For(string checkCode) => Library.Where(r => r.CheckCode == checkCode).ToList();
}
