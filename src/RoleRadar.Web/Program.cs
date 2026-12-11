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
builder.Services.AddOpenApi();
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

app.MapOpenApi().CacheOutput("api");

var api = app.MapGroup("/api").RequireRateLimiting("api").CacheOutput("api").WithTags("RoleRadar");
api.MapGet("/stats", async (MarketSnapshotService s, CancellationToken ct) => (await s.GetAsync(ct)).Stats)
    .WithSummary("Market-wide numbers: adverts, distinct roles, duplicate, agency and hidden-salary shares.");
api.MapGet("/roles", async (MarketSnapshotService s, int? minScore, string? q, CancellationToken ct) =>
    {
        var snapshot = await s.GetAsync(ct);
        return new RoleQuery(minScore, q).Apply(snapshot.Roles.Where(r => s.IsLive(r.Cluster)))
            .Select(RoleSummary.From).ToList();
    })
    .WithSummary("Live roles, best signal first. Filter by minimum score (0-100) and a title search.");
api.MapGet("/history", async (MarketHistoryService h, int? days, CancellationToken ct) => await h.GetAsync(days ?? 90, ct))
    .WithSummary("The market day by day (default last 90 days, at most 366): live roles, new roles, shares, median pay and skill counts. Backfilled days were rebuilt from stored adverts.");

// RSS for any search: a saved search becomes an alert in any feed reader, with no accounts or emails.
app.MapGet("/feed.xml", async (HttpContext http, MarketSnapshotService s, TimeProvider clock, int? minScore, string? q, CancellationToken ct) =>
    {
        var snapshot = await s.GetAsync(ct);
        var root = new Uri($"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}/");
        var feed = RssFeed.Build(snapshot.Roles.Where(r => s.IsLive(r.Cluster)), root,
            new RoleQuery(minScore, q is { Length: > 100 } ? q[..100] : q), clock.GetUtcNow());
        return Results.Text(feed.Declaration + Environment.NewLine + feed.ToString(), "application/rss+xml; charset=utf-8");
    })
    .RequireRateLimiting("api").CacheOutput("api").ExcludeFromDescription();

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();

public partial class Program;
