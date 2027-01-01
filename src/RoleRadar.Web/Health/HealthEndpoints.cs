using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace RoleRadar.Web.Health;

/// <summary>
/// The two health endpoints, which answer different questions:
/// <list type="bullet">
/// <item><c>/health</c> (readiness, then liveness): has this copy finished starting, and is it alive? Docker's HEALTHCHECK
/// calls it, and a rolling deploy sends traffic to the new copy only once it answers 200, so it is 503 until the warm-up
/// has tried to build the analysis (<see cref="StartupReadinessCheck"/>, round 4, PR 08). After that it runs no checks: a
/// job board or the database failing must never take the site off the air while it can still serve what it has.</item>
/// <item><c>/health/details</c> (functional health, for an uptime monitor and people): is the database reachable and is
/// new data arriving? JSON, with HTTP 200 for Healthy and Degraded and 503 for Unhealthy. A monitor alerts only on the
/// 503; Degraded (a partial or failed fetch while data is still fresh) shows in the JSON.</item>
/// </list>
/// </summary>
public static class HealthEndpoints
{
    public const string Database = "database";
    public const string Ingestion = "ingestion";
    public const string Ready = "ready";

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
            .AddCheck<IngestionFreshnessCheck>(Ingestion, timeout: timeout)
            .AddCheck<StartupReadinessCheck>(Ready, tags: [Ready]);
        return services;
    }

    public static IEndpointRouteBuilder MapRoleRadarHealthChecks(this IEndpointRouteBuilder app)
    {
        // Anything but Healthy is 503, so traffic waits for the warm-up; the body says "Healthy" or "Starting".
        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            Predicate = c => c.Tags.Contains(Ready),
            ResponseWriter = (http, report) =>
            {
                http.Response.ContentType = "text/plain; charset=utf-8";
                return http.Response.WriteAsync(report.Status == HealthStatus.Healthy ? "Healthy" : "Starting");
            },
            ResultStatusCodes =
            {
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
            },
        });
        app.MapHealthChecks("/health/details", new HealthCheckOptions
        {
            Predicate = c => !c.Tags.Contains(Ready),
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
