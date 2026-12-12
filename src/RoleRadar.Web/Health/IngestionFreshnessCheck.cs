using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Web.Health;

/// <summary>When the app started: the first fetch gets the same grace as any later one.</summary>
public sealed record AppStartTime(DateTimeOffset At);

/// <summary>
/// Is the site still getting new data? A run brought data when its outcome is Complete or Partial (Partial means some
/// searches worked). The outcome is used rather than the search counts because runs recorded before those counts existed
/// have zeros there, however they went.
/// <list type="bullet">
/// <item>Healthy: data arrived within <see cref="StaleAfter"/> and the latest run was Complete; also when no job board is
/// configured (demo data), and while the first fetch after startup is still due.</item>
/// <item>Degraded: data is fresh, but the latest run was Partial or Failed.</item>
/// <item>Unhealthy: no data for longer than <see cref="StaleAfter"/>.</item>
/// </list>
/// </summary>
public sealed class IngestionFreshnessCheck(
    RoleRadarDbContext db,
    IngestionService ingestion,
    IOptions<RoleRadarOptions> options,
    AppStartTime started,
    TimeProvider clock) : IHealthCheck
{
    /// <summary>Two polling intervals plus an hour for a slow fetch: one missed poll is fine, two in a row are not.</summary>
    public static TimeSpan StaleAfter(double ingestEveryHours) => TimeSpan.FromHours(2 * ingestEveryHours + 1);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        if (!ingestion.AnySourceConfigured)
            return HealthCheckResult.Healthy("No job board is configured, so the site serves demo data and fetches nothing.");

        var now = clock.GetUtcNow();
        var staleAfter = StaleAfter(options.Value.IngestEveryHours);
        // Ids increase with time, so the highest id is the latest run.
        var latest = await db.IngestionRuns.AsNoTracking().OrderByDescending(r => r.Id).Select(r => (IngestionOutcome?)r.Outcome)
            .FirstOrDefaultAsync(ct);
        var lastData = await db.IngestionRuns.AsNoTracking().Where(r => r.Outcome != IngestionOutcome.Failed)
            .OrderByDescending(r => r.Id).Select(r => (DateTimeOffset?)(r.FinishedAt ?? r.StartedAt)).FirstOrDefaultAsync(ct);

        var data = new Dictionary<string, object>
        {
            ["staleAfterHours"] = staleAfter.TotalHours,
            ["latestOutcome"] = latest?.ToString() ?? "none",
        };
        if (lastData is not { } at)
        {
            var since = now - started.At;
            return since <= staleAfter
                ? HealthCheckResult.Healthy($"Waiting for the first fetch: the app started {Elapsed(since)} ago.", data)
                : HealthCheckResult.Unhealthy($"No fetch has brought in data since the app started {Elapsed(since)} ago.", data: data);
        }

        var age = now - at;
        data["lastDataAt"] = at.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);   // "Z", not "+00:00", which JSON escapes
        data["hoursSinceLastData"] = Math.Round(age.TotalHours, 1);
        if (age > staleAfter)
            return HealthCheckResult.Unhealthy($"No new data for {Elapsed(age)}; it should arrive every {options.Value.IngestEveryHours:0.##} h.", data: data);
        if (latest is not IngestionOutcome.Complete)
            return HealthCheckResult.Degraded($"The latest fetch was {latest}; the last data arrived {Elapsed(age)} ago.", data: data);
        return HealthCheckResult.Healthy($"Last data {Elapsed(age)} ago.", data);
    }

    /// <summary>"45 min", "2 h 10 min", "3 d 4 h": enough precision for a check measured in hours.</summary>
    internal static string Elapsed(TimeSpan span) => span switch
    {
        { TotalHours: < 1 } => $"{Math.Max(0, (int)span.TotalMinutes)} min",
        { TotalDays: < 1 } => $"{(int)span.TotalHours} h {span.Minutes} min",
        _ => $"{(int)span.TotalDays} d {span.Hours} h",
    };
}
