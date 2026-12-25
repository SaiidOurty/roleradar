namespace RoleRadar.Web;

/// <summary>
/// The key actions counted (#157), as <c>data-track</c> names on the element clicked; js/analytics.js sends them to Google
/// Analytics as events, only after the visitor accepts (#186). Names use Google's snake_case. Each answers a product
/// question; no name or property ever carries search text, a postcode or advert content (the only property is the
/// advert's site, on <see cref="AdvertClick"/>).
/// </summary>
public static class AnalyticsEvents
{
    /// <summary>An advert link on a role page: do visitors go on to apply?</summary>
    public const string AdvertClick = "advert_click";

    /// <summary>Mark as applied: is the applied tracker used?</summary>
    public const string AppliedMark = "applied_mark";

    /// <summary>Save this search: is saved search worth building on?</summary>
    public const string SearchSave = "search_save";

    /// <summary>Check this advert on /check.</summary>
    public const string ScamCheck = "scam_check";

    /// <summary>Explain this role: the AI feature, which costs per call.</summary>
    public const string RoleExplain = "role_explain";

    /// <summary>The Map view switch: is the map worth its upkeep?</summary>
    public const string MapView = "map_view";
}
