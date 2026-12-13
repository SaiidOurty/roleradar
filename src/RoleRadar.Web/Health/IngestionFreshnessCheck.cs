using System.Globalization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using static RoleRadar.Web.Components.Shared.UiFormat;

namespace RoleRadar.Web.Health;

/// <summary>When the app started: the first fetch gets the same grace as any later one.</summary>
public sealed record AppStartTime(DateTimeOffset At);

/// <summary>
/// Is the site still getting new data? The verdict comes from <see cref="DataFreshness"/>, through
/// <see cref="SiteHealthService"/>. This class only turns it into a health status (Ok is Healthy, Warning is Degraded,
/// Failing is Unhealthy) and into words.
/// </summary>
public sealed class IngestionFreshnessCheck(SiteHealthService health, AppStartTime started) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        var report = await health.GetFreshnessAsync(started.At, ct);
        var description = Describe(report);
        var data = Data(report);
        return report.Freshness.Level switch
        {
            FreshnessLevel.Ok => HealthCheckResult.Healthy(description, data),
            FreshnessLevel.Warning => HealthCheckResult.Degraded(description, data: data),
            _ => HealthCheckResult.Unhealthy(description, data: data),
        };
    }

    private static string Describe(FreshnessReport report)
    {
        var f = report.Freshness;
        var age = f.Age is { } a ? Elapsed(a) : "";
        return f.Reason switch
        {
            FreshnessReason.NoSourceConfigured => "No job board is configured, so the site serves demo data and fetches nothing.",
            FreshnessReason.WaitingForFirstFetch => $"Waiting for the first fetch: the app started {Elapsed(f.SinceStart)} ago.",
            FreshnessReason.FirstFetchFailed =>
                $"No fetch has brought in data yet: the latest fetch was {report.LatestOutcome}; the app started {Elapsed(f.SinceStart)} ago.",
            FreshnessReason.NoDataSinceStart => $"No fetch has brought in data since the app started {Elapsed(f.SinceStart)} ago.",
            FreshnessReason.Stale => $"No new data for {age}; it should arrive every {f.PollEvery.TotalHours:0.##} h.",
            FreshnessReason.LatestFetchIncomplete => $"The latest fetch was {report.LatestOutcome}; the last data arrived {age} ago.",
            _ => $"Last data {age} ago.",
        };
    }

    /// <summary>The figures behind the verdict, for the JSON. Times are UTC ending in "Z" ("+00:00" would be escaped).</summary>
    private static Dictionary<string, object> Data(FreshnessReport report)
    {
        if (report.Freshness.Reason == FreshnessReason.NoSourceConfigured) return [];
        var data = new Dictionary<string, object>
        {
            ["staleAfterHours"] = report.Freshness.StaleAfter.TotalHours,
            ["latestOutcome"] = report.LatestOutcome?.ToString() ?? "none",
        };
        if (report.LastDataAt is { } at && report.Freshness.Age is { } age)
        {
            data["lastDataAt"] = at.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
            data["hoursSinceLastData"] = Math.Round(age.TotalHours, 1);
        }
        return data;
    }
}
