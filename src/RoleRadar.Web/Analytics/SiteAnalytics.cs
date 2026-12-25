using System.Text.RegularExpressions;

namespace RoleRadar.Web;

/// <summary>
/// Google Analytics 4 with consent (#186, replacing Umami from #144). The page carries only the site's own
/// js/analytics.js (with the measurement ID and domain) and the cookie banner; that script loads Google's tag only after
/// the visitor accepts, and sends page addresses without their query string, so a postcode typed into a search never
/// reaches Google. This class holds the checked settings and the Content-Security-Policy that lets Google's tag run.
/// With no valid ID and domain, nothing loads, no banner shows and the policy stays self-only.
/// </summary>
public sealed partial class SiteAnalytics
{
    public const string ScriptOrigin = "https://www.googletagmanager.com";
    public const string SendOrigins = "https://*.google-analytics.com https://*.analytics.google.com https://*.googletagmanager.com";
    public const string ImageOrigins = "https://*.google-analytics.com https://*.googletagmanager.com";

    public SiteAnalytics(AnalyticsOptions options)
    {
        var id = options.GoogleMeasurementId is { } i && MeasurementIdPattern().IsMatch(i) ? i : null;
        var domain = options.Domain is { } d && HostName().IsMatch(d) ? d : null;
        Enabled = id is not null && domain is not null;
        MeasurementId = Enabled ? id : null;
        Domain = Enabled ? domain : null;

        ContentSecurityPolicy = Enabled
            ? SecurityHeaders.ContentSecurityPolicy
                .Replace("script-src 'self';", $"script-src 'self' {ScriptOrigin};")
                .Replace("connect-src 'self';", $"connect-src 'self' {SendOrigins};")
                .Replace("img-src 'self' data:;", $"img-src 'self' data: {ImageOrigins};")
            : SecurityHeaders.ContentSecurityPolicy;
    }

    public bool Enabled { get; }

    /// <summary>The GA4 measurement ID, or null when analytics is off.</summary>
    public string? MeasurementId { get; }

    /// <summary>The host visits are counted on, or null when analytics is off.</summary>
    public string? Domain { get; }

    /// <summary>The site's policy, plus Google's tag, send and pixel origins when analytics is on.</summary>
    public string ContentSecurityPolicy { get; }

    /// <summary>
    /// A data-track event name or property value (#157), or null when analytics is off, so Blazor leaves the attribute out
    /// and a page carries nothing for analytics.
    /// </summary>
    public string? Track(string value) => Enabled ? value : null;

    [GeneratedRegex(@"^G-[A-Z0-9]{4,16}$")]
    private static partial Regex MeasurementIdPattern();

    [GeneratedRegex(@"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$")]
    private static partial Regex HostName();
}
