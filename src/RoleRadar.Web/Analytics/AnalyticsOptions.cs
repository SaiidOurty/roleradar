namespace RoleRadar.Web;

/// <summary>
/// The "Analytics" settings (#144). Both values are public (they end up in every page), so they live in appsettings.json;
/// leave either empty to load no analytics at all, as Development does.
/// </summary>
public sealed class AnalyticsOptions
{
    /// <summary>The Umami Cloud website id, a GUID.</summary>
    public string? UmamiWebsiteId { get; set; }

    /// <summary>The only host Umami counts visits on, so local and test runs are never counted.</summary>
    public string? Domain { get; set; }
}
