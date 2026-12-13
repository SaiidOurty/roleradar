using RoleRadar.Infrastructure.Companies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace RoleRadar.Infrastructure.Data;

/// <summary>What the status page shows from the database.</summary>
/// <param name="History">One entry per recorded day, oldest first; Backfilled when every row that day was rebuilt.</param>
/// <param name="RecentRuns">The latest fetches, newest first.</param>
public sealed record SiteStatus(
    int Listings,
    int CachedInsights,
    int CompaniesChecked,
    int CompaniesFound,
    VisaSponsorRead? LatestSponsorRead,
    IReadOnlyList<(DateOnly Day, bool Backfilled)> History,
    IReadOnlyList<IngestionRun> RecentRuns);

/// <summary>Reads the status page's figures, so the page itself never queries the database.</summary>
public sealed class SiteStatusService(RoleRadarDbContext db, ILogger<SiteStatusService> log)
{
    public const int RecentRunCount = 12;

    /// <summary>The status details, or unavailable while the database can't be read.</summary>
    public Task<OptionalRead<SiteStatus?>> TryGetAsync(CancellationToken ct = default) =>
        OptionalRead<SiteStatus?>.FromAsync(async () => await GetAsync(ct), null, log, "Site status details");

    public async Task<SiteStatus> GetAsync(CancellationToken ct = default)
    {
        var listings = await db.Listings.CountAsync(ct);
        var insights = await db.RoleInsights.CountAsync(ct);
        var checkedCount = await db.Companies.CountAsync(ct);
        var found = await db.Companies.CountAsync(c => c.Found, ct);
        var sponsorRead = await db.VisaSponsorReads.AsNoTracking().OrderByDescending(r => r.ListedOn).FirstOrDefaultAsync(ct);
        var days = await db.MarketDays.AsNoTracking().Select(d => new { d.Day, d.Backfilled }).ToListAsync(ct);
        var history = days.GroupBy(d => d.Day).OrderBy(g => g.Key).Select(g => (g.Key, g.All(d => d.Backfilled))).ToList();
        // Ids increase with time, so the newest runs are the highest ids.
        var runs = await db.IngestionRuns.AsNoTracking().OrderByDescending(r => r.Id).Take(RecentRunCount).ToListAsync(ct);
        return new SiteStatus(listings, insights, checkedCount, found, sponsorRead, history, runs);
    }
}
