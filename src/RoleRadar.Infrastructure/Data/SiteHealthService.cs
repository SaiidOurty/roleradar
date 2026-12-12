using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Infrastructure.Data;

/// <summary>The freshness verdict and the run details behind it.</summary>
/// <param name="LatestOutcome">The latest run's outcome; null before any run.</param>
/// <param name="LastDataAt">When the last run that brought data finished; null when none has.</param>
public sealed record FreshnessReport(Freshness Freshness, IngestionOutcome? LatestOutcome, DateTimeOffset? LastDataAt);

/// <summary>
/// Reads what the health checks need from the database, so they never query it themselves. The freshness rule itself is
/// <see cref="DataFreshness"/>.
/// </summary>
public sealed class SiteHealthService(
    RoleRadarDbContext db,
    IngestionService ingestion,
    IOptions<RoleRadarOptions> options,
    TimeProvider clock)
{
    public Task<bool> CanReachDatabaseAsync(CancellationToken ct = default) => db.Database.CanConnectAsync(ct);

    /// <param name="startedAt">When the app started, for the first fetch's grace period.</param>
    public async Task<FreshnessReport> GetFreshnessAsync(DateTimeOffset startedAt, CancellationToken ct = default)
    {
        IngestionOutcome? latest = null;
        DateTimeOffset? lastDataAt = null;
        // In demo mode nothing is fetched, so there is nothing to read.
        if (ingestion.AnySourceConfigured)
        {
            // Ids increase with time, so the highest id is the latest run. A run brought data unless it Failed: Partial
            // means some searches worked. Runs recorded before the search counts existed have zeros there however they
            // went, so the outcome decides, not the counts.
            latest = await db.IngestionRuns.AsNoTracking().OrderByDescending(r => r.Id)
                .Select(r => (IngestionOutcome?)r.Outcome).FirstOrDefaultAsync(ct);
            lastDataAt = await db.IngestionRuns.AsNoTracking().Where(r => r.Outcome != IngestionOutcome.Failed)
                .OrderByDescending(r => r.Id).Select(r => (DateTimeOffset?)(r.FinishedAt ?? r.StartedAt)).FirstOrDefaultAsync(ct);
        }

        var freshness = DataFreshness.Assess(ingestion.AnySourceConfigured, ToLatestFetch(latest), lastDataAt, startedAt,
            clock.GetUtcNow(), TimeSpan.FromHours(options.Value.IngestEveryHours));
        return new FreshnessReport(freshness, latest, lastDataAt);
    }

    private static LatestFetch ToLatestFetch(IngestionOutcome? outcome) => outcome switch
    {
        null => LatestFetch.None,
        IngestionOutcome.Complete => LatestFetch.Complete,
        _ => LatestFetch.Incomplete,
    };
}
