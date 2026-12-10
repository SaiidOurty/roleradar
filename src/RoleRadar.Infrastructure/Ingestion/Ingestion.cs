using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Ingestion;

public sealed class RoleRadarOptions
{
    /// <summary>Searches run against each configured job board on every poll.</summary>
    public List<string> Queries { get; set; } = [".NET developer", "C# developer", "Blazor developer"];
    public string? Location { get; set; }
    public double IngestEveryHours { get; set; } = 6;

    /// <summary>Listings seen within this many days count as "live".</summary>
    public int LiveWindowDays { get; set; } = 3;

    /// <summary>How far back history is kept for repost detection.</summary>
    public int HistoryDays { get; set; } = 120;

    /// <summary>Load a synthetic, clearly labelled dataset when no job board is configured.</summary>
    public bool SeedDemoData { get; set; } = true;
}

/// <summary>
/// Holds the latest analysed snapshot. Clustering is O(n²) over a few thousand
/// listings, so it runs once per ingestion (or every few minutes), not per page view.
/// </summary>
public sealed class MarketSnapshotService(IServiceScopeFactory scopes, IOptions<RoleRadarOptions> options, TimeProvider clock)
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private MarketSnapshot? _snapshot;

    public void Invalidate() => _snapshot = null;

    public async Task<MarketSnapshot> GetAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        if (_snapshot is { } s && now - s.GeneratedAt < MaxAge) return s;

        await _gate.WaitAsync(ct);
        try
        {
            if (_snapshot is { } again && now - again.GeneratedAt < MaxAge) return again;
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            var cutoff = now.AddDays(-options.Value.HistoryDays);
            // Filter in memory: SQLite can't translate DateTimeOffset comparisons.
            var listings = (await db.Listings.AsNoTracking().ToListAsync(ct))
                .Where(l => l.LastSeenAt >= cutoff)
                .ToList();
            _snapshot = MarketAnalyzer.Analyze(listings.Where(RelevanceFilter.IsRelevant).ToList(), now);
            return _snapshot;
        }
        finally
        {
            _gate.Release();
        }
    }

    public bool IsLive(RoleCluster cluster) =>
        cluster.LastSeenAt >= clock.GetUtcNow().AddDays(-options.Value.LiveWindowDays);
}

public sealed class IngestionService(
    IEnumerable<IJobSource> sources,
    PostcodeTowns towns,
    ListingStore store,
    RoleRadarDbContext db,
    IOptions<RoleRadarOptions> options,
    TimeProvider clock,
    ILogger<IngestionService> log)
{
    public bool AnySourceConfigured => sources.Any(s => s.IsConfigured);

    public async Task<IngestionRun> RunAsync(CancellationToken ct)
    {
        var run = new IngestionRun { StartedAt = clock.GetUtcNow() };
        var configured = sources.Where(s => s.IsConfigured).ToList();
        run.Sources = string.Join(", ", configured.Select(s => s.Source));
        try
        {
            var fetched = new List<JobListing>();
            foreach (var source in configured)
            foreach (var query in options.Value.Queries)
            {
                var found = await source.SearchAsync(query, options.Value.Location, ct);
                log.LogInformation("{Source}: {Count} listings for '{Query}'", source.Source, found.Count, query);
                fetched.AddRange(found);
            }

            var relevant = fetched.Where(RelevanceFilter.IsRelevant).ToList();
            var dropped = fetched.Except(relevant).Select(l => l.Title).Distinct().ToList();
            log.LogInformation("Kept {Relevant} of {Fetched} listings as .NET roles; dropped {Dropped} off-topic titles, e.g. {Examples}",
                relevant.Count, fetched.Count, dropped.Count, string.Join(" | ", dropped.Take(25)));
            await towns.ResolveAsync(relevant, ct);

            var result = await store.UpsertAsync(relevant, clock.GetUtcNow(), ct);
            run.Fetched = fetched.Count;
            run.Added = result.Added;
            run.Updated = result.Updated;

            var purged = await store.PurgeNotSeenSinceAsync(clock.GetUtcNow().AddDays(-options.Value.HistoryDays), ct);
            if (purged > 0) log.LogInformation("Deleted {Count} listings not seen for {Days} days", purged, options.Value.HistoryDays);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Ingestion failed");
            run.Error = ex.Message;
        }

        run.FinishedAt = clock.GetUtcNow();
        db.IngestionRuns.Add(run);
        await db.SaveChangesAsync(ct);
        return run;
    }
}

/// <summary>Polls the job boards on a schedule and refreshes the analysed snapshot.</summary>
public sealed class IngestionWorker(
    IServiceScopeFactory scopes,
    MarketSnapshotService snapshots,
    IOptions<RoleRadarOptions> options,
    ILogger<IngestionWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(Math.Max(0.25, options.Value.IngestEveryHours)));
        do
        {
            using var scope = scopes.CreateScope();
            var ingestion = scope.ServiceProvider.GetRequiredService<IngestionService>();
            if (!ingestion.AnySourceConfigured)
            {
                log.LogInformation("No job board API keys configured; skipping ingestion.");
                continue;
            }
            var run = await ingestion.RunAsync(stoppingToken);
            log.LogInformation("Ingestion finished: {Added} new, {Updated} seen again", run.Added, run.Updated);
            snapshots.Invalidate();
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
