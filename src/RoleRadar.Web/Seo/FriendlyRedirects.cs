namespace RoleRadar.Web;

/// <summary>
/// Permanent (301) redirects from names people guess or share to the page that has them (round 3, PR 12: /articles and
/// /how-it-works gave "Ping can't find that page"). The query string is kept. One list, so adding a name is one line.
/// </summary>
public static class FriendlyRedirects
{
    /// <summary>Old or guessed path, and the page it goes to. Never a path a page already uses.</summary>
    public static readonly IReadOnlyDictionary<string, string> Paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["/articles"] = "/blog",
        ["/article"] = "/blog",
        ["/news"] = "/blog",
        ["/posts"] = "/blog",
        ["/how-it-works"] = "/about",
        ["/about-us"] = "/about",
        ["/method"] = "/methodology",
        ["/methods"] = "/methodology",
        ["/scoring"] = "/methodology",
        ["/how-we-score"] = "/methodology",
        ["/how-scores-work"] = "/methodology",
        ["/contact-us"] = "/contact",
        ["/privacy-policy"] = "/privacy",
        ["/cookie-policy"] = "/cookies",
        ["/terms-and-conditions"] = "/terms",
        ["/terms-of-use"] = "/terms",
        ["/docs"] = "/api-docs",
        ["/saved-searches"] = "/searches",
        ["/tracker"] = "/applied",
        ["/jobs"] = "/",
        ["/check-an-advert"] = "/check",
        ["/scam-check"] = "/check",
        ["/market"] = "/insights",
        ["/agencies"] = "/advertisers",
    };

    public static void MapFriendlyRedirects(this WebApplication app)
    {
        foreach (var (from, to) in Paths)
            app.MapGet(from, (HttpContext http) => Results.Redirect(to + http.Request.QueryString, permanent: true)).ExcludeFromDescription();

        // A role link typed in the singular: /role/reed-57682088 is /roles/reed-57682088.
        app.MapGet("/role/{key}", (string key, HttpContext http) =>
                Results.Redirect($"/roles/{Uri.EscapeDataString(key)}{http.Request.QueryString}", permanent: true))
            .ExcludeFromDescription();
    }
}
