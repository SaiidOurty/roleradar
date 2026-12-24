using System.Text.RegularExpressions;

namespace RoleRadar.Web;

/// <summary>
/// Cookieless page-view counting with Umami Cloud (#144): the script tag for the head and the Content-Security-Policy that
/// lets it run. The script sets no cookies and writes nothing to the browser; it skips visitors who send Do Not Track and
/// drops query strings, so a postcode typed into a search never reaches it (the privacy page promises districts only).
/// With no valid id and domain, nothing loads and the policy stays self-only.
/// </summary>
public sealed partial class SiteAnalytics
{
    public const string ScriptOrigin = "https://cloud.umami.is";
    public const string SendOrigin = "https://gateway.umami.is";

    public SiteAnalytics(AnalyticsOptions options)
    {
        var id = Guid.TryParse(options.UmamiWebsiteId, out var guid) ? guid.ToString() : null;
        var domain = options.Domain is { } d && HostName().IsMatch(d) ? d : null;
        Enabled = id is not null && domain is not null;

        ScriptTag = Enabled
            ? $"<script defer src=\"{ScriptOrigin}/script.js\" data-website-id=\"{id}\" data-domains=\"{domain}\" data-do-not-track=\"true\" data-exclude-search=\"true\"></script>"
            : "";
        ContentSecurityPolicy = Enabled
            ? SecurityHeaders.ContentSecurityPolicy
                .Replace("script-src 'self';", $"script-src 'self' {ScriptOrigin};")
                .Replace("connect-src 'self';", $"connect-src 'self' {SendOrigin};")
            : SecurityHeaders.ContentSecurityPolicy;
    }

    public bool Enabled { get; }

    /// <summary>The &lt;script&gt; for the head, or empty when analytics is off.</summary>
    public string ScriptTag { get; }

    /// <summary>The site's policy, plus Umami's script and send origins when analytics is on.</summary>
    public string ContentSecurityPolicy { get; }

    /// <summary>
    /// A data-umami-event name or property value (#157), or null when analytics is off, so Blazor leaves the attribute out
    /// and a page carries nothing from Umami.
    /// </summary>
    public string? Track(string value) => Enabled ? value : null;

    [GeneratedRegex(@"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$")]
    private static partial Regex HostName();
}
