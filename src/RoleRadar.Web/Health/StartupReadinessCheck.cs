using Microsoft.Extensions.Diagnostics.HealthChecks;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Web.Health;

/// <summary>
/// /health's only check (round 4, PR 08): Unhealthy until this copy has finished warming up (<see cref="StartupReadiness"/>),
/// then Healthy for good. It never looks at the database or the job boards, so once a copy is up, nothing outside it can
/// take it off the air.
/// </summary>
public sealed class StartupReadinessCheck(StartupReadiness readiness) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(readiness.IsReady
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Starting: the analysis is still loading."));
}
