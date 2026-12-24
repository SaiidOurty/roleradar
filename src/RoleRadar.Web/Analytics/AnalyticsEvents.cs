namespace RoleRadar.Web;

/// <summary>
/// The key actions counted in Umami (#157), as <c>data-umami-event</c> names on the element clicked. Umami's own script
/// sends them, so there is no new origin, cookie or storage. Each answers a product question; no name or property ever
/// carries search text, a postcode or advert content (the only property is the advert's site, on <see cref="AdvertClick"/>).
/// </summary>
public static class AnalyticsEvents
{
    /// <summary>An advert link on a role page: do visitors go on to apply?</summary>
    public const string AdvertClick = "advert-click";

    /// <summary>Mark as applied: is the applied tracker used?</summary>
    public const string AppliedMark = "applied-mark";

    /// <summary>Save this search: is saved search worth building on?</summary>
    public const string SearchSave = "search-save";

    /// <summary>Check this advert on /check.</summary>
    public const string ScamCheck = "scam-check";

    /// <summary>Explain this role: the AI feature, which costs per call.</summary>
    public const string RoleExplain = "role-explain";

    /// <summary>The Map view switch: is the map worth its upkeep?</summary>
    public const string MapView = "map-view";
}
