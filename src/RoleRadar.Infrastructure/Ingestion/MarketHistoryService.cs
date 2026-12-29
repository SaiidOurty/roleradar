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
    OverseasAdverts overseas,
    ILogger<MarketHistoryService> log)
{
    /// <summary>Measures today, replacing an earlier measurement from today, and fills any missing past days.</summary>
    public async Task RecordAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var listings = overseas.Split(await ListingsForHistoryAsync(now, ct)).Uk;   // history leaves adverts abroad out too (#83)
        // A day with any row at all counts as recorded, whatever its categories.
        var recorded = (await db.MarketDays.Select(d => d.Day).Distinct().ToListAsync(ct)).ToHashSet();

        var backfill = MarketHistory.DaysToBackfill(listings, today, recorded, options.Value.HistoryDays);
        foreach (var day in backfill)
            db.MarketDays.AddRange(MarketHistory.Measure(listings, day, options.Value.LiveWindowDays, now, backfilled: true));

        var measured = MarketHistory.Measure(listings, today, options.Value.LiveWindowDays, now, backfilled: false);
        var existing = await db.MarketDays.Where(d => d.Day == today).ToDictionaryAsync(d => d.Category, ct);
        foreach (var row in measured)
        {
            if (existing.Remove(row.Category, out var stored)) db.Entry(stored).CurrentValues.SetValues(row);
            else db.MarketDays.Add(row);
        }
        // A category whose last live role went away since the earlier run today has no row now.
        db.MarketDays.RemoveRange(existing.Values);

        await db.SaveChangesAsync(ct);
        if (backfill.Count > 0)
            log.LogInformation("Market history: rebuilt {Days} past days from stored adverts", backfill.Count);
        var all = measured[0];
        log.LogInformation("Market history: {Day} has {Roles} live roles ({New} new) across {Categories} categories",
            today.ToString("yyyy-MM-dd"), all.LiveRoles, all.NewRoles, measured.Count - 1);
    }

    /// <summary>As <see cref="GetAsync"/>, or unavailable (no days) while the database can't be read.</summary>
    public Task<OptionalRead<IReadOnlyList<MarketDay>>> TryGetAsync(int days, string? category = null, CancellationToken ct = default) =>
        OptionalRead<IReadOnlyList<MarketDay>>.FromAsync(() => GetAsync(days, category, ct), [], log, "Market history");

    /// <summary>Every category's day rows (not the whole market's) over the last days, for the /jobs pages' index rule.</summary>
    public Task<OptionalRead<IReadOnlyList<MarketDay>>> TryGetEveryCategoryAsync(int days, CancellationToken ct = default) =>
        OptionalRead<IReadOnlyList<MarketDay>>.FromAsync(async () =>
        {
            var from = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-Math.Clamp(days, 1, 366));
            IReadOnlyList<MarketDay> rows = await db.MarketDays.AsNoTracking()
                .Where(d => d.Category != MarketDay.AllCategories && d.Day > from)
                .OrderBy(d => d.Day)
                .ToListAsync(ct);
            return rows;
        }, [], log, "Market history");

    /// <param name="category">A category key, or null for the whole market.</param>
    public async Task<IReadOnlyList<MarketDay>> GetAsync(int days, string? category = null, CancellationToken ct = default)
    {
        var key = category ?? MarketDay.AllCategories;
        var from = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-Math.Clamp(days, 1, 366));
        return await db.MarketDays.AsNoTracking()
            .Where(d => d.Category == key && d.Day > from)
            .OrderBy(d => d.Day)
            .ToListAsync(ct);
    }

    /// <summary>
    /// Relevant adverts from the job boards in use now. A board that has been switched off would
    /// otherwise leave a jump in the history while its last adverts age out. Employers' own boards are left out (round 4,
    /// PR 16): their adverts and pay would look like a change in the market on the day they were switched on.
    /// </summary>
    private async Task<IReadOnlyList<JobListing>> ListingsForHistoryAsync(DateTimeOffset now, CancellationToken ct)
    {
        var boards = JobBoards.Configured(sources).Where(s => !s.IsEmployerBoard()).ToHashSet();
        var cutoff = now.AddDays(-options.Value.HistoryDays);
        return await db.Listings.AsNoTracking().Where(l => boards.Contains(l.Source) && l.LastSeenAt >= cutoff).ToListAsync(ct);
    }
}
