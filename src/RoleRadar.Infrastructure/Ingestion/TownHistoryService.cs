using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;

namespace RoleRadar.Infrastructure.Ingestion;

/// <summary>
/// Records each town's live roles for today after the analysis is rebuilt (round 4, PR 07b), and each job type's in each
/// town (PR 07c), replacing an earlier count from today, so the /jobs/in and /jobs/{type}/in pages' index rules
/// (<see cref="JobPages.IndexedTowns"/>, <see cref="JobPages.IndexedTypeTowns"/>) have a history to settle over. Unlike
/// the market history it can't be rebuilt for past days: towns come from where the snapshot places each role.
/// </summary>
public sealed class TownHistoryService(
    RoleRadarDbContext db,
    MarketSnapshotService snapshots,
    JobTownMap towns,
    TimeProvider clock,
    ILogger<TownHistoryService> log)
{
    /// <summary>Today's count per town from the analysis in memory; nothing when none has been built yet.</summary>
    public async Task RecordAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        // The analysis the poll just rebuilt, or the one already in memory: recording never builds one itself.
        if (snapshots.Current is not { } snapshot)
        {
            log.LogInformation("Town history: no analysis in memory yet, nothing recorded");
            return;
        }
        // Only roles a job board advertises: employers' own boards are newer (round 4, PR 16), and counting their roles would
        // look like towns growing.
        var counts = towns.RolesByTown(snapshot.LiveRoles.Where(r => EmployerBoards.CountsInHistory(r.Cluster)), snapshot.PointOf);

        var existing = await db.TownDays.Where(d => d.Day == today).ToDictionaryAsync(d => d.Town, ct);
        foreach (var (town, roles) in counts)
        {
            if (existing.Remove(town, out var stored)) (stored.LiveRoles, stored.RecordedAt) = (roles.Count, now);
            else db.TownDays.Add(new TownDay { Day = today, Town = town, LiveRoles = roles.Count, RecordedAt = now });
        }
        // A town whose last live role went away since the earlier run today has no row now.
        db.TownDays.RemoveRange(existing.Values);

        var types = counts.SelectMany(t => t.Value.GroupBy(r => r.Cluster.Category, StringComparer.Ordinal)
            .Select(g => (Category: g.Key, Town: t.Key, Roles: g.Count())));
        var existingTypes = await db.TypeTownDays.Where(d => d.Day == today).ToDictionaryAsync(d => (d.Category, d.Town), ct);
        foreach (var (category, town, roles) in types)
        {
            if (existingTypes.Remove((category, town), out var stored)) (stored.LiveRoles, stored.RecordedAt) = (roles, now);
            else db.TypeTownDays.Add(new TypeTownDay { Day = today, Category = category, Town = town, LiveRoles = roles, RecordedAt = now });
        }
        db.TypeTownDays.RemoveRange(existingTypes.Values);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Town history: {Day} has live roles in {Towns} towns", today.ToString("yyyy-MM-dd"), counts.Count);
    }

    /// <summary>The stored type-in-town rows of the last days, for the index rule.</summary>
    public Task<OptionalRead<IReadOnlyList<TypeTownDay>>> TryGetTypeTownsAsync(int days, CancellationToken ct = default) =>
        OptionalRead<IReadOnlyList<TypeTownDay>>.FromAsync(async () =>
        {
            var from = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-Math.Clamp(days, 1, 366));
            IReadOnlyList<TypeTownDay> rows = await db.TypeTownDays.AsNoTracking().Where(d => d.Day > from).OrderBy(d => d.Day).ToListAsync(ct);
            return rows;
        }, [], log, "Type-in-town history");

    /// <summary>The stored rows of the last days, for the index rule.</summary>
    public Task<OptionalRead<IReadOnlyList<TownDay>>> TryGetAsync(int days, CancellationToken ct = default) =>
        OptionalRead<IReadOnlyList<TownDay>>.FromAsync(async () =>
        {
            var from = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-Math.Clamp(days, 1, 366));
            IReadOnlyList<TownDay> rows = await db.TownDays.AsNoTracking().Where(d => d.Day > from).OrderBy(d => d.Day).ToListAsync(ct);
            return rows;
        }, [], log, "Town history");
}
