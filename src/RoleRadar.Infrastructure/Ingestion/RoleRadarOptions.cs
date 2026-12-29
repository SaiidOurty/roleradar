
namespace RoleRadar.Infrastructure.Ingestion;

public sealed class RoleRadarOptions
{
    // The searches run on each poll are defined per category in RoleRadar.Core.Categories.
    public string? Location { get; set; }
    /// <summary>Hours between fetches: from 0.25 to 168, and shorter than the live window (checked at startup).</summary>
    public double IngestEveryHours { get; set; } = 6;

    /// <summary>
    /// Seconds the app keeps answering requests after it's told to stop, before it shuts down: 0 to 25 (round 4, PR 08).
    /// During a rolling deploy the proxy can still send a request or two to the old copy as it goes; this lets them finish.
    /// </summary>
    public int ShutdownDrainSeconds { get; set; } = 5;

    /// <summary>Listings seen within this many days count as "live".</summary>
    public int LiveWindowDays { get; set; } = 3;

    /// <summary>How far back history is kept for repost detection.</summary>
    public int HistoryDays { get; set; } = 120;

    /// <summary>Load a synthetic, clearly labelled dataset when no job board is configured.</summary>
    public bool SeedDemoData { get; set; } = true;

    /// <summary>
    /// The site's public address, e.g. https://roleradar.example. Links in the RSS feed use it; when unset they
    /// fall back to the request's own address, which a client controls through the Host header.
    /// </summary>
    public string? PublicUrl { get; set; }

    /// <summary>
    /// Other addresses of the site, comma-separated (the sslip address before roleradar.uk, and www). Requests for them are
    /// redirected permanently to <see cref="PublicUrl"/> with the same path and query (#122, #124). Empty: no redirect.
    /// </summary>
    public string? RedirectHosts { get; set; }

    /// <summary>
    /// How many calls to postcodes.io visitors' place lookups may make per minute, across the app. Answers found
    /// locally don't count. Past it, a lookup says "busy, try again" and roles are shown without distances.
    /// </summary>
    public int VisitorLookupsPerMinute { get; set; } = 30;

    /// <summary>Of those, how many one visitor (an IP address, or a page's circuit) may use each minute (#63).</summary>
    public int VisitorLookupsPerVisitorPerMinute { get; set; } = 10;

    /// <summary>
    /// Path to the UK basemap for the roles map (#88), a PMTiles archive kept on a volume outside the image (see
    /// docs/map-tiles.md). Unset, missing or unreadable: the map view is hidden and the role list works as before.
    /// </summary>
    public string? MapFile { get; set; }
}
