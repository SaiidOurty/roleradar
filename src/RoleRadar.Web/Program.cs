using RoleRadar.Core;
using RoleRadar.Infrastructure;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Web.Components;
using Microsoft.AspNetCore.DataProtection;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using RoleRadar.Web;
using RoleRadar.Infrastructure.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddRoleRadar(builder.Configuration);
builder.Services.AddHealthChecks();
// Keys live in the database so antiforgery tokens and Blazor circuits survive redeploys.
builder.Services.AddDataProtection()
    .SetApplicationName("RoleRadar")
    .PersistKeysToDbContext<RoleRadarDbContext>();
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // Coolify/Traefik terminates TLS and forwards the original scheme.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

// Public API: 60 requests a minute per client IP (the real IP, after forwarded headers),
// and identical queries served from a 60-second cache.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("api", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddOutputCache(o =>
    o.AddPolicy("api", p => p.Expire(TimeSpan.FromSeconds(60)).SetVaryByQuery("*")));

var app = builder.Build();

await app.Services.InitialiseRoleRadarAsync();

app.UseForwardedHeaders();
app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseRateLimiter();
app.UseOutputCache();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapHealthChecks("/health");

var api = app.MapGroup("/api").RequireRateLimiting("api").CacheOutput("api");
api.MapGet("/stats", async (MarketSnapshotService s, CancellationToken ct) => (await s.GetAsync(ct)).Stats);
api.MapGet("/roles", async (MarketSnapshotService s, int? minScore, string? q, CancellationToken ct) =>
{
    var snapshot = await s.GetAsync(ct);
    return snapshot.Roles
        .Where(r => s.IsLive(r.Cluster))
        .Where(r => r.Signal.Score >= (minScore ?? 0))
        .Where(r => string.IsNullOrWhiteSpace(q) || r.Cluster.Title.Contains(q, StringComparison.OrdinalIgnoreCase))
        .Select(r => new
        {
            id = r.Cluster.Key,
            title = r.Cluster.Title,
            location = r.Cluster.Location,
            seniority = r.Cluster.Seniority.ToString(),
            adverts = r.Cluster.Listings.Count,
            posters = r.Cluster.Posters,
            agencies = r.Cluster.AgencyPosterCount,
            reposts = r.Cluster.RepostCount,
            salary = r.Cluster.DisclosedSalary is { } d ? new { min = d.Min, max = d.Max, estimated = false } :
                     r.EstimatedSalary is { } e ? new { min = e.P25, max = e.P75, estimated = true } : null,
            firstSeen = r.Cluster.FirstSeenAt,
            score = r.Signal.Score,
            verdict = r.Signal.Verdict.ToString(),
            flags = r.Signal.Flags.Select(f => f.Code),
        });
});

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();

public partial class Program;
