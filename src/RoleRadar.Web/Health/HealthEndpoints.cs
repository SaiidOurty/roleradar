using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace RoleRadar.Web.Health;

/// <summary>
/// The two health endpoints, which answer different questions:
/// <list type="bullet">
/// <item><c>/health</c> (liveness): is the process alive? Docker's HEALTHCHECK calls it, and Traefik stops routing to a
/// container that isn't healthy, so it runs no checks: a job board or the database failing must never take the site off
/// the air while it can still serve what it has.</item>
/// <item><c>/health/details</c> (functional health, for an uptime monitor and people): is the database reachable and is
/// new data arriving? JSON, with HTTP 200 for Healthy and Degraded and 503 for Unhealthy. A monitor alerts only on the
/// 503; Degraded (a partial or failed fetch while data is still fresh) shows in the JSON.</item>
/// </list>
/// </summary>
public static class HealthEndpoints
{
    public const string Database = "database";
    public const string Ingestion = "ingestion";

    /// <summary>
    /// Longest a request waits for a check before counting it Unhealthy. It holds even when the database hangs and its
    /// driver ignores cancellation: <see cref="RoleRadar.Infrastructure.Data.SiteHealthService"/> stops waiting itself.
    /// </summary>
    public static readonly TimeSpan DefaultCheckTimeout = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="startedAt">When the app started, for the first fetch's grace period.</param>
    /// <param name="checkTimeout">The per-check limit; <see cref="DefaultCheckTimeout"/> unless a test needs a shorter one.</param>
    public static IServiceCollection AddRoleRadarHealthChecks(this IServiceCollection services, DateTimeOffset startedAt,
        TimeSpan? checkTimeout = null)
    {
        var timeout = checkTimeout ?? DefaultCheckTimeout;
        services.AddSingleton(new AppStartTime(startedAt));
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>(Database, timeout: timeout)
            .AddCheck<IngestionFreshnessCheck>(Ingestion, timeout: timeout);
        return services;
    }

    public static IEndpointRouteBuilder MapRoleRadarHealthChecks(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/details", new HealthCheckOptions
        {
            ResponseWriter = WriteDetailsAsync,
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status200OK,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
        });
        return app;
    }

    /// <summary>
    /// The report as JSON. A check that threw or timed out carries the exception's message as its description, and that
    /// can name a server or a connection detail, so only the checks' own descriptions are ever written.
    /// </summary>
    private static Task WriteDetailsAsync(HttpContext http, HealthReport report)
    {
        http.Response.ContentType = "application/json; charset=utf-8";
        return JsonSerializer.SerializeAsync(http.Response.Body, new
        {
            Status = report.Status.ToString(),
            DurationMs = (int)report.TotalDuration.TotalMilliseconds,
            Checks = report.Entries.Select(e => new
            {
                Name = e.Key,
                Status = e.Value.Status.ToString(),
                Description = e.Value.Exception is null ? e.Value.Description : "The check failed or timed out.",
                DurationMs = (int)e.Value.Duration.TotalMilliseconds,
                e.Value.Data,
            }),
        }, Json, http.RequestAborted);
    }
}
