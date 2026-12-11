using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Ingestion;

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
        // Reads each new advert's full details once; the snapshot is rebuilt to use what they say.
        await StepAsync("Reading advert details", async () =>
        {
            if (await sp.GetRequiredService<AdvertDetailService>().RunAsync(ct) > 0) await snapshots.RefreshAsync(ct);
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
