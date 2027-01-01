using Microsoft.Extensions.Diagnostics.HealthChecks;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Web.Health;

/// <summary>
/// /health's only check (round 4, PR 08): Degraded until this copy has finished warming up (<see cref="StartupReadiness"/>),
/// then Healthy for good. It never looks at the database or the job boards, so once a copy is up, nothing outside it can
/// take it off the air.
/// <para>
/// Starting is Degraded, not Unhealthy: it is expected, not a fault, and the health check service logs every Unhealthy
/// result as an error, which the CI page check rightly treats as a failure. /health still answers 503 while Degraded
/// (<see cref="HealthEndpoints"/>), so a rolling deploy waits for the warm-up exactly as before.
/// </para>
/// </summary>
public sealed class StartupReadinessCheck(StartupReadiness readiness) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(readiness.IsReady
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("Starting: the analysis is still loading."));
}
