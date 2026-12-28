using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace RoleRadar.Infrastructure.Ingestion;

/// <summary>
/// Builds the snapshot once at startup, in the background: the app starts serving (and /health answers) at once, and
/// the first visitor doesn't pay for the build. It runs after migrations, since hosted services start after
/// <c>InitialiseRoleRadarAsync</c>, and in demo mode too, where the worker never rebuilds. A failure is logged by
/// <see cref="MarketSnapshotService"/>, and its backoff applies.
/// When it has tried, success or not, it marks <see cref="StartupReadiness"/>, which /health waits for (round 4, PR 08).
/// </summary>
public sealed class SnapshotWarmUp(MarketSnapshotService snapshots, StartupReadiness readiness, ILogger<SnapshotWarmUp> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();   // never hold up startup, not even for the part of the build that runs synchronously
        try { await snapshots.GetAsync(stoppingToken); }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception)
        {
            log.LogInformation("Warm-up didn't build the analysis; a request will try again once the backoff has passed");
        }
        finally
        {
            readiness.MarkReady();
        }
    }
}
