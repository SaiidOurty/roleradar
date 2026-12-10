using JobSignal.Core;
using JobSignal.Infrastructure;
using JobSignal.Infrastructure.Ingestion;
using JobSignal.Web.Components;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddJobSignal(builder.Configuration);
builder.Services.AddHealthChecks();
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // Coolify/Traefik terminates TLS and forwards the original scheme.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

await app.Services.InitialiseJobSignalAsync();

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapStaticAssets();
app.MapHealthChecks("/health");

var api = app.MapGroup("/api");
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
