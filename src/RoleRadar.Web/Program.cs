using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Web.Components;
using Microsoft.AspNetCore.DataProtection;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using RoleRadar.Web;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Web.Health;
using RoleRadar.Web.Map;
using RoleRadar.Web.Places;
using Polaris.Cms.Blazor;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddRoleRadar(builder.Configuration);
builder.Services.AddVisitorKeys();   // whose share of the place-lookup calls a lookup takes (#63)
builder.Services.AddRoleRadarHealthChecks(startedAt: TimeProvider.System.GetUtcNow());
builder.Services.AddScoped<RoleRadar.Web.Components.Shared.AppliedStore>();
builder.Services.AddScoped<RoleRadar.Web.Components.Shared.SavedSearchStore>();
builder.Services.AddScoped<RoleRadar.Web.Components.Shared.ProfileStore>();
builder.Services.AddScoped<RoleRadar.Web.Components.Shared.CvReader>();
builder.Services.AddScoped<RoleRadar.Web.Components.Shared.CvStore>();
builder.Services.AddScoped<RoleRadar.Web.Components.Shared.FileDownload>();
builder.Services.AddScoped<RoleRadar.Web.Components.Shared.ClipboardCopy>();
builder.Services.AddRoleRadarMapTiles();   // the map file service and its per-visitor limit (#88)
builder.Services.AddOpenApi();
// Keys live in the database so antiforgery tokens and Blazor circuits survive redeploys.
builder.Services.AddDataProtection()
    .SetApplicationName("RoleRadar")
    .PersistKeysToDbContext<RoleRadarDbContext>();
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // Coolify/Traefik terminates TLS and forwards the original scheme.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Trust forwarded headers only from private (Docker network) addresses, where Traefik runs. If the container
    // port were ever published, a client couldn't then fake X-Forwarded-For to dodge the per-IP rate limit.
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
    foreach (var range in new[] { "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "127.0.0.0/8", "::1/128", "fc00::/7" })
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(range));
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
// The contact form (#188): 5 messages an hour per IP, held only in memory.
builder.Services.AddSingleton<ContactRateLimit>();
builder.Services.AddOutputCache(o =>
    o.AddPolicy("api", p => p.Expire(TimeSpan.FromSeconds(60)).SetVaryByQuery("*")));

// docker-compose falls back to a well-known database password for local runs: refuse it anywhere else.
if (!builder.Environment.IsDevelopment() &&
    builder.Configuration.GetConnectionString("RoleRadar")?.Contains("Password=roleradar-local", StringComparison.OrdinalIgnoreCase) == true)
    throw new InvalidOperationException("The database is using the local default password. Set SERVICE_PASSWORD_POSTGRES.");

// No analysis and its last rebuild just failed: 503 with Retry-After instead of a generic error (#54).
builder.Services.AddExceptionHandler<SnapshotUnavailableHandler>();

// Insights figures, worked out once per snapshot and category (#140).
builder.Services.AddSingleton<InsightsReports>();
builder.Services.AddScoped<JobTypeIndex>();
builder.Services.AddScoped<JobTownIndex>();
builder.Services.AddSingleton<JobTownRoles>();
builder.Services.AddSingleton<CvBenchmarks>();

// The blog's CMS (#152): Polaris runs as a private server beside the app (Polaris:ServerUrl); this adds its client, and
// UsePolaris below puts its admin, API and images on the site's own domain.
builder.Services.AddPolaris();
builder.Services.AddSingleton<BlogArticles>();

// Google Analytics 4, loaded only after the visitor accepts; off unless the "Analytics" settings name a site (#144, #186).
builder.Services.AddSingleton(new SiteAnalytics(builder.Configuration.GetSection("Analytics").Get<AnalyticsOptions>() ?? new()));

var app = builder.Build();

// Round 4, PR 08: told to stop, keep serving for a few seconds first, so the requests the proxy still sends to this copy
// during a rolling deploy get an answer. The stopping callbacks run before the server stops listening.
var drain = TimeSpan.FromSeconds(app.Services.GetRequiredService<IOptions<RoleRadarOptions>>().Value.ShutdownDrainSeconds);
if (drain > TimeSpan.Zero)
    app.Lifetime.ApplicationStopping.Register(() => Thread.Sleep(drain));

await app.Services.InitialiseRoleRadarAsync();

app.UseForwardedHeaders();
// Behind Cloudflare's proxy, the visitor's own address, so per-IP limits stay per visitor (#121). A no-op with the proxy off.
app.Use((http, next) => { CloudflareClientIp.Apply(http); return next(http); });
// Old addresses of the site go to the public one, before anything else runs (#122).
var siteOptions = app.Services.GetRequiredService<IOptions<RoleRadarOptions>>().Value;
var legacyHosts = new LegacyHostRedirect(
    Uri.TryCreate(siteOptions.PublicUrl, UriKind.Absolute, out var publicUrl) ? publicUrl : null,
    LegacyHostRedirect.Hosts(siteOptions.RedirectHosts));
app.Use(legacyHosts.InvokeAsync);
app.UseSecurityHeaders(app.Services.GetRequiredService<SiteAnalytics>().ContentSecurityPolicy);
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(new ExceptionHandlerOptions
    {
        ExceptionHandlingPath = "/Error",
        CreateScopeForErrors = true,
        StatusCodeSelector = SnapshotUnavailableHandler.StatusFor,
    });
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
// After the error pages and before rate limits, caching and antiforgery, as Polaris asks: /studio, /api/cms, /api/mcp
// and /media go to the Polaris server, and an address that isn't found can be a redirect set in the admin.
app.UsePolaris();
app.UseRateLimiter();
app.UseOutputCache();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRoleRadarHealthChecks();

app.MapOpenApi().CacheOutput("api");

app.MapRoleRadarApi();
app.MapRoleRadarCrawlFiles();
app.MapFriendlyRedirects();
app.MapRoleRadarMapTiles();
// Checked once at startup, so a missing map file is in the log from the first minute, not the first map visit.
_ = app.Services.GetRequiredService<MapTiles>().IsAvailable;

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();

public partial class Program;
