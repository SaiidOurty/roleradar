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
builder.Services.AddScoped<RoleRadar.Web.Components.Shared.AppliedStore>();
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
// Every endpoint takes an optional category key (see /api/categories); leave it out for all of UK tech.
// An unknown key is a 400 rather than silently meaning "everything".
static bool UnknownCategory(string? category) =>
    !string.IsNullOrEmpty(category) && !string.Equals(category, "all", StringComparison.OrdinalIgnoreCase) && Categories.Find(category) is null;
static IResult BadCategory() => Results.Problem("Unknown category. GET /api/categories lists the keys.", statusCode: 400);
// "remote", "hybrid" or "office"; null when absent. A value that is none of those is refused.
static bool TryMode(string? mode, out WorkMode? parsed)
{
    parsed = null;
    if (string.IsNullOrWhiteSpace(mode)) return true;
    if (!Enum.TryParse<WorkMode>(mode, ignoreCase: true, out var m) || m == WorkMode.Unknown || int.TryParse(mode, out _)) return false;
    parsed = m;
    return true;
}
static IResult BadMode() => Results.Problem("mode must be remote, hybrid or office.", statusCode: 400);

api.MapGet("/categories", () => Categories.All.Select(c => new { c.Key, c.Name, c.Searches }))
    .WithSummary("The job categories Role Radar tracks, with the job-board searches behind each.");
api.MapGet("/stats", async (MarketSnapshotService s, string? category, CancellationToken ct) =>
        UnknownCategory(category) ? BadCategory() : Results.Ok((await s.GetAsync(ct)).StatsFor(Categories.Find(category)?.Key)))
    .WithSummary("Market numbers, for all of UK tech or one category: adverts, distinct roles, duplicate, agency and hidden-salary shares.");
api.MapGet("/roles", async (MarketSnapshotService s, int? minScore, string? q, string? category, bool? sponsor, string? mode, bool? contract, string? ir35, CancellationToken ct) =>
    {
        if (UnknownCategory(category)) return BadCategory();
        if (!TryMode(mode, out var workMode)) return BadMode();
        Ir35? ir35Status = ir35?.ToLowerInvariant() switch { null or "" => null, "outside" => Ir35.Outside, "inside" => Ir35.Inside, _ => Ir35.Unknown };
        if (ir35Status == Ir35.Unknown) return Results.Problem("ir35 must be outside or inside.", statusCode: 400);
        var snapshot = await s.GetAsync(ct);
        return Results.Ok(new RoleQuery(minScore, q, Categories.Find(category)?.Key, sponsor == true, workMode, contract, ir35Status).Apply(snapshot.Roles.Where(r => s.IsLive(r.Cluster)))
            .Select(RoleSummary.From).ToList());
    })
    .WithSummary("Live roles, best signal first. Filter by category, minimum score (0-100), a title search, sponsor=true for employers licensed to sponsor Skilled Worker visas, mode=remote|hybrid|office, contract=true|false and ir35=outside|inside.");
api.MapGet("/history", async (MarketHistoryService h, int? days, string? category, CancellationToken ct) =>
        UnknownCategory(category) ? BadCategory() : Results.Ok(await h.GetAsync(days ?? 90, Categories.Find(category)?.Key, ct)))
    .WithSummary("The market day by day (default last 90 days, at most 366), for all of UK tech or one category: live roles, new roles, shares, median pay and skill counts. Backfilled days were rebuilt from stored adverts.");

// RSS for any search: a saved search becomes an alert in any feed reader, with no accounts or emails.
app.MapGet("/feed.xml", async (HttpContext http, MarketSnapshotService s, TimeProvider clock, int? minScore, string? q, string? category, bool? sponsor, string? mode, bool? contract, string? ir35, CancellationToken ct) =>
    {
        if (UnknownCategory(category)) return BadCategory();
        if (!TryMode(mode, out var workMode)) return BadMode();
        Ir35? ir35Status = ir35?.ToLowerInvariant() switch { null or "" => null, "outside" => Ir35.Outside, "inside" => Ir35.Inside, _ => Ir35.Unknown };
        if (ir35Status == Ir35.Unknown) return Results.Problem("ir35 must be outside or inside.", statusCode: 400);
        var snapshot = await s.GetAsync(ct);
        var root = new Uri($"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}/");
        var feed = RssFeed.Build(snapshot.Roles.Where(r => s.IsLive(r.Cluster)), root,
            new RoleQuery(minScore, q is { Length: > 100 } ? q[..100] : q, Categories.Find(category)?.Key, sponsor == true, workMode, contract, ir35Status), clock.GetUtcNow());
        return Results.Text(feed.Declaration + Environment.NewLine + feed.ToString(), "application/rss+xml; charset=utf-8");
    })
    .RequireRateLimiting("api").CacheOutput("api").ExcludeFromDescription();

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();

public partial class Program;
