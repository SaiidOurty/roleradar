
namespace RoleRadar.Infrastructure.Ingestion;

public sealed class RoleRadarOptions
{
    // The searches run on each poll are defined per category in RoleRadar.Core.Categories.
    public string? Location { get; set; }
    /// <summary>Hours between fetches: from 0.25 to 168, and shorter than the live window (checked at startup).</summary>
    public double IngestEveryHours { get; set; } = 6;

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
}
