using Microsoft.Extensions.Diagnostics.HealthChecks;
using RoleRadar.Infrastructure.Data;

namespace RoleRadar.Web.Health;

/// <summary>
/// Can the app reach its database? Pages can still render from the in-memory analysis while it's down, so without this
/// check nothing would show it. Its time limit is set where it's registered, with the other health checks.
/// </summary>
public sealed class DatabaseHealthCheck(SiteHealthService health) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        await health.CanReachDatabaseAsync(ct)
            ? HealthCheckResult.Healthy("Connected.")
            : HealthCheckResult.Unhealthy("Cannot reach the database.");
}
