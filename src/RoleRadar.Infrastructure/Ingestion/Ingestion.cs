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
    // The searches run on each poll are defined per category in RoleRadar.Core.Categories.
    public string? Location { get; set; }
    public double IngestEveryHours { get; set; } = 6;

    /// <summary>Listings seen within this many days count as "live".</summary>
    public int LiveWindowDays { get; set; } = 3;

    /// <summary>How far back history is kept for repost detection.</summary>
    public int HistoryDays { get; set; } = 120;

    /// <summary>Load a synthetic, clearly labelled dataset when no job board is configured.</summary>
    public bool SeedDemoData { get; set; } = true;

    /// <summary>
    /// The site's public address, e.g. https://roleradar.example. Links in the RSS feed use it; when unset they
    /// fall back to the request's own address, which a client controls through the Host header.
    /// </summary>
    public string? PublicUrl { get; set; }
}

/// <summary>
/// Holds the latest analysed snapshot and serves it instantly. Analysis runs after each
/// ingestion and, because ages and "live" depend on the clock, in the background once the
/// snapshot is older than <see cref="MaxAge"/>. Only the very first request waits.
/// </summary>
public sealed class MarketSnapshotService(
    IServiceScopeFactory scopes,
    IOptions<RoleRadarOptions> options,
    TimeProvider clock,
    ILogger<MarketSnapshotService> log)
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile MarketSnapshot? _snapshot;
    private int _refreshing;

    public async Task<MarketSnapshot> GetAsync(CancellationToken ct = default)
    {
        if (_snapshot is { } current)
        {
            if (clock.GetUtcNow() - current.GeneratedAt >= MaxAge) StartBackgroundRefresh();
            return current;
        }
        return await RefreshAsync(ct);
    }

    /// <summary>Re-analyses the stored listings and swaps in the result. One analysis runs at a time.</summary>
    public async Task<MarketSnapshot> RefreshAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            var cutoff = now.AddDays(-options.Value.HistoryDays);
            var listings = await db.Listings.AsNoTracking().Where(l => l.LastSeenAt >= cutoff).ToListAsync(ct);
            var companies = await db.Companies.AsNoTracking().ToDictionaryAsync(c => c.PosterKey, ct);
            var sponsors = await db.VisaSponsors.AsNoTracking().ToDictionaryAsync(s => s.Key, ct);
            var snapshot = MarketAnalyzer.Analyze(listings, now, companies: companies.Count == 0 ? null : companies,
                sponsors: sponsors.Count == 0 ? null : sponsors);
            _snapshot = snapshot;
            return snapshot;
        }
        finally
        {
            _gate.Release();
        }
    }

    private void StartBackgroundRefresh()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try { await RefreshAsync(); }
            catch (Exception ex) { log.LogError(ex, "Background snapshot refresh failed; serving the previous snapshot"); }
            finally { Volatile.Write(ref _refreshing, 0); }
        });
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
            foreach (var category in Categories.All)
            foreach (var query in category.Searches)
            {
                var found = await source.SearchAsync(query, options.Value.Location, ct);
                log.LogInformation("{Source}: {Count} listings for '{Query}' ({Category})", source.Source, found.Count, query, category.Key);
                foreach (var l in found) l.SearchCategory = category.Key;
                fetched.AddRange(found);
            }

            // Searches overlap ("React developer" and "Front end developer"); the first search to find an advert keeps it.
            var unique = fetched.DistinctBy(l => l.SourceKey).ToList();
            var relevant = unique.Where(l => CategoryClassifier.Classify(l) is not null).ToList();
            var dropped = unique.Except(relevant).Select(l => l.Title).Distinct().ToList();
            log.LogInformation("Kept {Relevant} of {Fetched} adverts as tech roles; dropped {Dropped} off-topic titles, e.g. {Examples}",
                relevant.Count, unique.Count, dropped.Count, string.Join(" | ", dropped.Take(25)));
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
            // One bad poll (database down, a job board failing) must not end the loop: an exception escaping
            // ExecuteAsync stops the whole host, taking the site down with it.
            try { await PollOnceAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Polling failed; trying again at the next interval");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task PollOnceAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        var ingestion = sp.GetRequiredService<IngestionService>();
        if (!ingestion.AnySourceConfigured)
        {
            log.LogInformation("No job board API keys configured; skipping ingestion.");
            return;
        }
        var run = await ingestion.RunAsync(ct);
        log.LogInformation("Ingestion finished: {Added} new, {Updated} seen again", run.Added, run.Updated);
        await snapshots.RefreshAsync(ct);

        // The follow-up steps are nice-to-haves: each one failing is logged and the rest still run.
        await StepAsync("Recording market history", () => sp.GetRequiredService<MarketHistoryService>().RecordAsync(ct));
        // Checked after the fetch so new advertisers are covered; the snapshot is rebuilt to show the results.
        await StepAsync("Companies House checks", async () =>
        {
            if (await sp.GetRequiredService<Companies.CompanyCheckService>().RunAsync(ct) > 0) await snapshots.RefreshAsync(ct);
        });
        // The register is republished most working days; a new edition is read once and the snapshot rebuilt.
        await StepAsync("Reading the visa sponsor register", async () =>
        {
            if (await sp.GetRequiredService<Companies.VisaSponsorService>().RefreshAsync(ct)) await snapshots.RefreshAsync(ct);
        });
    }

    private async Task StepAsync(string name, Func<Task> step)
    {
        try { await step(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "{Step} failed", name);
        }
    }
}
