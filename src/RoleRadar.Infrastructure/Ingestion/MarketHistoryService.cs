using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Ingestion;

/// <summary>
/// Records one <see cref="MarketDay"/> per day after ingestion, and on first use rebuilds the
/// days before history started from the stored adverts' sighting dates.
/// </summary>
public sealed class MarketHistoryService(
    RoleRadarDbContext db,
    IEnumerable<IJobSource> sources,
    IOptions<RoleRadarOptions> options,
    TimeProvider clock,
    ILogger<MarketHistoryService> log)
{
    /// <summary>Measures today, replacing an earlier measurement from today, and fills any missing past days.</summary>
    public async Task RecordAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var listings = await ListingsForHistoryAsync(now, ct);
        var recorded = (await db.MarketDays.Where(d => d.Category == MarketDay.AllCategories)
            .Select(d => d.Day).ToListAsync(ct)).ToHashSet();

        var backfill = MarketHistory.DaysToBackfill(listings, today, recorded, options.Value.HistoryDays);
        foreach (var day in backfill)
            db.MarketDays.Add(MarketHistory.Measure(listings, day, options.Value.LiveWindowDays, now, backfilled: true));

        var measured = MarketHistory.Measure(listings, today, options.Value.LiveWindowDays, now, backfilled: false);
        var existing = await db.MarketDays.FindAsync([today, MarketDay.AllCategories], ct);
        if (existing is null) db.MarketDays.Add(measured);
        else db.Entry(existing).CurrentValues.SetValues(measured);

        await db.SaveChangesAsync(ct);
        if (backfill.Count > 0)
            log.LogInformation("Market history: rebuilt {Days} past days from stored adverts", backfill.Count);
        log.LogInformation("Market history: {Day} has {Roles} live roles, {New} new", today, measured.LiveRoles, measured.NewRoles);
    }

    public async Task<IReadOnlyList<MarketDay>> GetAsync(int days, CancellationToken ct = default)
    {
        var from = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-Math.Clamp(days, 1, 366));
        return await db.MarketDays.AsNoTracking()
            .Where(d => d.Category == MarketDay.AllCategories && d.Day > from)
            .OrderBy(d => d.Day)
            .ToListAsync(ct);
    }

    /// <summary>
    /// Relevant adverts from the job boards in use now. A board that has been switched off would
    /// otherwise leave a jump in the history while its last adverts age out.
    /// </summary>
    private async Task<IReadOnlyList<JobListing>> ListingsForHistoryAsync(DateTimeOffset now, CancellationToken ct)
    {
        var boards = sources.Where(s => s.IsConfigured).Select(s => s.Source).ToHashSet();
        var cutoff = now.AddDays(-options.Value.HistoryDays);
        // Filtered in memory: SQLite can't translate DateTimeOffset comparisons.
        return (await db.Listings.AsNoTracking().ToListAsync(ct))
            .Where(l => boards.Contains(l.Source) && l.LastSeenAt >= cutoff && RelevanceFilter.IsRelevant(l))
            .ToList();
    }
}
