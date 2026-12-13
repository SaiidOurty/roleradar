using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Infrastructure.Data;

/// <summary>The freshness verdict and the run details behind it.</summary>
/// <param name="LatestOutcome">The latest run's outcome; null before any run.</param>
/// <param name="LastDataAt">When the last run that brought data finished; null when none has.</param>
public sealed record FreshnessReport(Freshness Freshness, IngestionOutcome? LatestOutcome, DateTimeOffset? LastDataAt);

/// <summary>
/// Reads what the health checks need from the database, so they never query it themselves. The freshness rule itself is
/// <see cref="DataFreshness"/>.
/// <para>
/// A database that hangs must not hang the health checks. Cancelling a query doesn't stop it: the driver asks the server
/// to cancel, and a frozen server never answers that either, so the driver waits for its own timeouts (about a minute).
/// So each read runs in its own scope, as <see cref="IngestionWorker"/>'s polls do, and callers stop waiting when their
/// token is cancelled. The read carries on in the background, and disposes its scope only when the driver has finished
/// with it. At most one read of each kind runs at a time: a caller arriving while one is still running waits for that
/// one instead of starting another, so a hung database never piles up connections.
/// </para>
/// </summary>
public sealed class SiteHealthService(IServiceScopeFactory scopes, IOptions<RoleRadarOptions> options, TimeProvider clock)
{
    private readonly Lock _gate = new();
    private Task<bool>? _connectionRead;
    private Task<RunsRead>? _runsRead;

    /// <summary>What the runs say, read in one go; nothing in demo mode, where nothing is fetched.</summary>
    private sealed record RunsRead(bool SourceConfigured, IngestionOutcome? Latest, DateTimeOffset? LastDataAt);

    public Task<bool> CanReachDatabaseAsync(CancellationToken ct = default) =>
        Shared(ref _connectionRead, async () =>
        {
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>().Database.CanConnectAsync();
        }).WaitAsync(ct);

    /// <param name="startedAt">When the app started, for the first fetch's grace period.</param>
    public async Task<FreshnessReport> GetFreshnessAsync(DateTimeOffset startedAt, CancellationToken ct = default)
    {
        var runs = await Shared(ref _runsRead, ReadRunsAsync).WaitAsync(ct);
        var freshness = DataFreshness.Assess(runs.SourceConfigured, ToLatestFetch(runs.Latest), runs.LastDataAt, startedAt,
            clock.GetUtcNow(), TimeSpan.FromHours(options.Value.IngestEveryHours));
        return new FreshnessReport(freshness, runs.Latest, runs.LastDataAt);
    }

    private async Task<RunsRead> ReadRunsAsync()
    {
        await using var scope = scopes.CreateAsyncScope();
        // In demo mode nothing is fetched, so there is nothing to read.
        if (!scope.ServiceProvider.GetRequiredService<IngestionService>().AnySourceConfigured) return new RunsRead(false, null, null);

        var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
        // Ids increase with time, so the highest id is the latest run. A run brought data unless it Failed: Partial means
        // some searches worked. Runs recorded before the search counts existed have zeros there however they went, so the
        // outcome decides, not the counts.
        var latest = await db.IngestionRuns.AsNoTracking().OrderByDescending(r => r.Id)
            .Select(r => (IngestionOutcome?)r.Outcome).FirstOrDefaultAsync();
        var lastDataAt = await db.IngestionRuns.AsNoTracking().Where(r => r.Outcome != IngestionOutcome.Failed)
            .OrderByDescending(r => r.Id).Select(r => (DateTimeOffset?)(r.FinishedAt ?? r.StartedAt)).FirstOrDefaultAsync();
        return new RunsRead(true, latest, lastDataAt);
    }

    /// <summary>
    /// The read already running in <paramref name="slot"/>, or a new one. Reads get no cancellation token: cancelling is
    /// what makes the driver wait on a frozen server, and one caller giving up must not cancel the read for the others.
    /// </summary>
    private Task<T> Shared<T>(ref Task<T>? slot, Func<Task<T>> read)
    {
        lock (_gate)
        {
            if (slot is { IsCompleted: false } running) return running;
            var started = Task.Run(read);
            // If every caller has stopped waiting, nobody sees a failure: mark it seen so it isn't reported as unobserved.
            started.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            return slot = started;
        }
    }

    private static LatestFetch ToLatestFetch(IngestionOutcome? outcome) => outcome switch
    {
        null => LatestFetch.None,
        IngestionOutcome.Complete => LatestFetch.Complete,
        _ => LatestFetch.Incomplete,
    };
}
