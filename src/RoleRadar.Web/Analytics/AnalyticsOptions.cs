namespace RoleRadar.Web;

/// <summary>
/// The "Analytics" settings (#144, Google Analytics since #186). Both values are public (they end up in every page), so
/// they live in appsettings.json; leave either empty to load no analytics at all, as Development does.
/// </summary>
public sealed class AnalyticsOptions
{
    /// <summary>The GA4 web stream's measurement ID, such as G-Z65D8Y4JLX.</summary>
    public string? GoogleMeasurementId { get; set; }

    /// <summary>The only host visits are counted on, so local and test runs are never counted.</summary>
    public string? Domain { get; set; }
}
