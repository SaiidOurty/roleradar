using RoleRadar.Core;
using RoleRadar.Infrastructure.Companies;
using RoleRadar.Infrastructure.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Data;

/// <summary>What the status page shows from the database.</summary>
/// <param name="History">One entry per recorded day, oldest first; Backfilled when every row that day was rebuilt.</param>
/// <param name="RecentRuns">The latest fetches, newest first.</param>
/// <param name="ReadInFull">Live Reed adverts whose full text has been read, of all live Reed adverts (round 3, PR 01).</param>
/// <param name="LastDetailsRun">The latest run reading advert details, if any.</param>
/// <param name="PagesToday">Advert pages checked since midnight (UTC), adverts they closed, and answers that said nothing (round 3, PR 02).</param>
/// <param name="LastPagesRun">The latest run checking advert pages, if any.</param>
/// <param name="Unmatched">
/// Live advertisers looked up on Companies House and not found (round 3, PR 13), most adverts first, at most
/// <see cref="SiteStatusService.UnmatchedShown"/>; <c>UnmatchedCount</c> is all of them.
/// </param>
public sealed record SiteStatus(
    int Listings,
    int CachedInsights,
    int CompaniesChecked,
    int CompaniesFound,
    VisaSponsorRead? LatestSponsorRead,
    IReadOnlyList<(DateOnly Day, bool Backfilled)> History,
    IReadOnlyList<IngestionRun> RecentRuns,
    (int Read, int Live) ReadInFull = default,
    StepRun? LastDetailsRun = null,
    (int Checked, int Closed, int Blocked) PagesToday = default,
    StepRun? LastPagesRun = null,
    IReadOnlyList<(string Name, int Adverts)>? Unmatched = null,
    int UnmatchedCount = 0)
{
    /// <summary>The share of live adverts read in full, rounded; null when there are none.</summary>
    public int? ReadInFullPercent => ReadInFull.Live == 0 ? null : (int)Math.Round(100.0 * ReadInFull.Read / ReadInFull.Live);
}

/// <summary>Reads the status page's figures, so the page itself never queries the database.</summary>
public sealed class SiteStatusService(RoleRadarDbContext db, IOptions<RoleRadarOptions> radar, TimeProvider clock, ILogger<SiteStatusService> log)
{
    public const int RecentRunCount = 12;

    /// <summary>The most unmatched advertisers listed by name on the status page.</summary>
    public const int UnmatchedShown = 50;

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
        // Live as the analysis counts it: seen in a search within the live window and not closed.
        var liveFrom = clock.GetUtcNow().AddDays(-radar.Value.LiveWindowDays);
        var live = db.Listings.Where(l => l.Source == JobSource.Reed && l.LastSeenAt >= liveFrom && l.ClosedAt == null);
        var readInFull = (await live.CountAsync(l => l.SkillNeeds != null, ct), await live.CountAsync(ct));
        var lastDetails = await LastRunAsync(StepRun.Details, ct);
        var today = new DateTimeOffset(clock.GetUtcNow().UtcDateTime.Date, TimeSpan.Zero);
        var pageRuns = await db.StepRuns.AsNoTracking().Where(r => r.Step == StepRun.Pages && r.StartedAt >= today)
            .Select(r => new { r.Done, r.Closed, r.Failed }).ToListAsync(ct);
        var pagesToday = (pageRuns.Sum(r => r.Done), pageRuns.Sum(r => r.Closed), pageRuns.Sum(r => r.Failed));
        var (unmatched, unmatchedCount) = await UnmatchedAsync(liveFrom, ct);
        return new SiteStatus(listings, insights, checkedCount, found, sponsorRead, history, runs, readInFull, lastDetails,
            pagesToday, await LastRunAsync(StepRun.Pages, ct), unmatched, unmatchedCount);
    }

    /// <summary>
    /// Live advertisers the register lookup didn't find, named as their adverts most often spell them. Grouped in memory:
    /// names are normalised by <see cref="Text.PosterKey"/>, which SQL can't run (as in the lookup itself). Two columns only.
    /// </summary>
    private async Task<(IReadOnlyList<(string Name, int Adverts)> Shown, int Count)> UnmatchedAsync(DateTimeOffset liveFrom, CancellationToken ct)
    {
        var notFound = (await db.Companies.AsNoTracking().Where(c => !c.Found).Select(c => c.PosterKey).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        if (notFound.Count == 0) return ([], 0);
        var all = (await db.Listings.AsNoTracking().Where(l => l.LastSeenAt >= liveFrom && l.ClosedAt == null).Select(l => l.Company).ToListAsync(ct))
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .GroupBy(Text.PosterKey)
            .Where(g => notFound.Contains(g.Key))
            .Select(g => (Name: g.CountBy(c => c).MaxBy(kv => kv.Value).Key, Adverts: g.Count()))
            .OrderByDescending(x => x.Adverts).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return (all.Take(UnmatchedShown).ToList(), all.Count);
    }

    private Task<StepRun?> LastRunAsync(string step, CancellationToken ct) =>
        db.StepRuns.AsNoTracking().Where(r => r.Step == step).OrderByDescending(r => r.Id).FirstOrDefaultAsync(ct);
}
