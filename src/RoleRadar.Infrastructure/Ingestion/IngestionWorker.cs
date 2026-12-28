using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RoleRadar.Infrastructure.Data;

namespace RoleRadar.Infrastructure.Ingestion;

/// <summary>Polls the job boards on a schedule and rebuilds the analysed snapshot once per poll, when something changed.</summary>
public sealed class IngestionWorker(
    IServiceScopeFactory scopes,
    MarketSnapshotService snapshots,
    IOptions<RoleRadarOptions> options,
    ILogger<IngestionWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(options.Value.IngestEveryHours));
        do
        {
            // One bad poll (database down, a job board failing) must not end the loop: an exception escaping
            // ExecuteAsync stops the whole host, taking the site down with it. That includes an HttpClient timeout, which is an
            // OperationCanceledException: only the stopping token cancelling means shutdown.
            try { await PollOnceAsync(stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError(ex, "Polling failed; trying again at the next interval");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// One poll: fetch, then the follow-up steps, then one rebuild of the analysis if any of them changed the data. Building
    /// it once, at the end, analyses the finished data instead of up to four partly updated versions.
    /// </summary>
    private async Task PollOnceAsync(CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        var ingestion = sp.GetRequiredService<IngestionService>();
        if (!ingestion.AnySourceConfigured)
        {
            log.LogInformation("No job board API keys configured; skipping ingestion.");
            return;
        }
        // Round 4, PR 08: while a deploy overlaps two copies, only one polls; the other waits for its next interval.
        await using var turn = await IngestionLock.TryTakeAsync(sp.GetRequiredService<Data.RoleRadarDbContext>(), ct);
        if (turn is null)
        {
            log.LogInformation("Another copy of the app is polling; skipping this poll.");
            return;
        }
        // Until the fetch says otherwise, assume it changed something: if it throws, it may have stored adverts first.
        var changed = true;
        try
        {
            var run = await ingestion.RunAsync(ct);
            log.LogInformation("Ingestion finished ({Outcome}): {Added} new, {Updated} seen again; {Succeeded} searches succeeded, {Failed} failed, {Retries} retries",
                run.Outcome, run.Added, run.Updated, run.SearchesSucceeded, run.SearchesFailed, run.Retries);
            changed = ChangedListings(run);

            // The follow-up steps are nice-to-haves: each one failing is logged and the rest still run.
            await StepAsync("Recording market history", () => sp.GetRequiredService<MarketHistoryService>().RecordAsync(ct), ct);
            // Each new place name is located once; unlocated ones are retried weekly.
            await DataStepAsync("Locating places", async () => await sp.GetRequiredService<Places.PlaceLocationService>().RunAsync(ct) > 0);
            // Checked after the fetch so new advertisers are covered.
            await DataStepAsync("Companies House checks", async () => await sp.GetRequiredService<Companies.CompanyCheckService>().RunAsync(ct) > 0);
            // Reads each new advert's full details once.
            await DataStepAsync("Reading advert details", async () => await sp.GetRequiredService<AdvertDetailService>().RunAsync(ct) > 0);
            // Live adverts' pages, once a day: a page Reed has taken down closes its advert the same day.
            await DataStepAsync("Checking advert pages", async () => await sp.GetRequiredService<AdvertPageCheckService>().RunAsync(ct) > 0);
            // The register is republished most working days; a new edition is read once.
            await DataStepAsync("Reading the visa sponsor register", () => sp.GetRequiredService<Companies.VisaSponsorService>().RefreshAsync(ct));
        }
        finally
        {
            // Also after a failure, so whatever did change is shown; not on shutdown.
            var analysis = !changed ? "unchanged, not rebuilt"
                : ct.IsCancellationRequested ? "not rebuilt: shutting down"
                : await StepAsync("Rebuilding the analysis", () => snapshots.RefreshAsync(ct), ct) ? "rebuilt"
                : "rebuild failed";
            // After the rebuild, which places each role: today's live roles per town, for the /jobs/in pages (round 4, PR 07b).
            if (!ct.IsCancellationRequested)
                await StepAsync("Recording town history", () => sp.GetRequiredService<TownHistoryService>().RecordAsync(ct), ct);
            log.LogInformation("Polling finished in {ElapsedMs} ms; analysis {Analysis}",
                (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds, analysis);
        }

        // A step that changes what the analysis reads. One that fails may have saved part of its work first (they save as
        // they go), so a failure counts as a change too.
        async Task DataStepAsync(string name, Func<Task<bool>> step)
        {
            if (!await StepAsync(name, async () => { if (await step()) changed = true; }, ct)) changed = true;
        }
    }

    /// <summary>
    /// Whether a fetch changed the stored adverts: adverts were stored or seen again, or a search worked (which lets old
    /// adverts be deleted). A fetch where every search failed changed nothing.
    /// </summary>
    private static bool ChangedListings(IngestionRun run) => run.SearchesSucceeded > 0 || run.Added + run.Updated > 0;

    /// <summary>Runs one step, logging its failure instead of throwing; returns whether it succeeded.</summary>
    private async Task<bool> StepAsync(string name, Func<Task> step, CancellationToken ct)
    {
        try
        {
            await step();
            return true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogError(ex, "{Step} failed", name);
            return false;
        }
    }
}
