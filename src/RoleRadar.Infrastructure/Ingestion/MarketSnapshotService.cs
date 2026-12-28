using System.Diagnostics;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Places;
using RoleRadar.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Ingestion;

/// <summary>
/// Holds the latest analysed snapshot and serves it instantly. Analysis runs after each ingestion and, because ages and
/// "live" depend on the clock, in the background once the snapshot is older than <see cref="MaxAge"/>. The warm-up
/// (<see cref="SnapshotWarmUp"/>) builds the first one at startup; a request only waits if it comes before that is done.
/// </summary>
/// <remarks>
/// Rebuilds that requests start (the first one, and background ones) are shared: concurrent callers wait on the same
/// one, and it runs until the app stops, whatever happens to the caller that started it. After any rebuild fails, those
/// aren't tried again for <see cref="RetryFailedAfter"/>: a stale snapshot keeps being served, and with none a request
/// fails at once with <see cref="SnapshotUnavailableException"/>. The worker's <see cref="RefreshAsync"/> always runs.
/// </remarks>
public sealed class MarketSnapshotService(
    IServiceScopeFactory scopes,
    IOptions<RoleRadarOptions> options,
    TimeProvider clock,
    ILogger<MarketSnapshotService> log,
    IHostApplicationLifetime? lifetime = null,
    OverseasAdverts? overseas = null)
{
    /// <summary>Which adverts are for jobs abroad (#83); the shipped reviewed list unless another is given.</summary>
    private readonly OverseasAdverts _overseas = overseas ?? OverseasPlacesData.Load();

    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);

    /// <summary>After a failed rebuild, how long requests wait before starting another one.</summary>
    public static readonly TimeSpan RetryFailedAfter = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _sync = new();
    private readonly CancellationToken _stopping = lifetime?.ApplicationStopping ?? CancellationToken.None;
    private volatile MarketSnapshot? _snapshot;
    private Task<MarketSnapshot>? _shared;                        // guarded by _sync
    private (DateTimeOffset At, Exception Error)? _lastFailure;   // guarded by _sync

    /// <summary>The analysis in memory, if one has been built; never starts a rebuild.</summary>
    public MarketSnapshot? Current => _snapshot;

    public async Task<MarketSnapshot> GetAsync(CancellationToken ct = default)
    {
        if (_snapshot is { } current)
        {
            if (!IsFresh(current) && Backoff() is null) _ = RefreshInBackgroundAsync();
            return current;
        }
        if (Backoff() is { } failed) throw new SnapshotUnavailableException(failed.RetryAt, failed.Error);
        // The caller's token ends only its own wait: the rebuild carries on for everyone else.
        return await SharedRebuild().WaitAsync(ct);
    }

    /// <summary>
    /// Re-analyses the stored listings and swaps in the result, always: the worker calls this after a poll that changed
    /// the data. One analysis runs at a time. Each one logs how long it took and how much it analysed.
    /// </summary>
    public async Task<MarketSnapshot> RefreshAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try { return await RebuildAsync(ct); }
        finally { _gate.Release(); }
    }

    private bool IsFresh(MarketSnapshot snapshot) => clock.GetUtcNow() - snapshot.GeneratedAt < MaxAge;

    /// <summary>The last failure and when requests may try again, while that is still ahead; otherwise null.</summary>
    private (DateTimeOffset RetryAt, Exception Error)? Backoff()
    {
        lock (_sync)
        {
            return _lastFailure is { } failure && failure.At + RetryFailedAfter > clock.GetUtcNow()
                ? (failure.At + RetryFailedAfter, failure.Error)
                : null;
        }
    }

    /// <summary>The rebuild in progress for requests, or a new one; it stops only when the app does.</summary>
    private Task<MarketSnapshot> SharedRebuild()
    {
        lock (_sync)
        {
            if (_shared is { IsCompleted: false } running) return running;
            return _shared = Task.Run(SharedRebuildAsync);
        }
    }

    private async Task<MarketSnapshot> SharedRebuildAsync()
    {
        await _gate.WaitAsync(_stopping);
        try
        {
            // Another rebuild (the worker's, or a shared one just finished) may have made this one unnecessary.
            if (_snapshot is { } current && IsFresh(current)) return current;
            return await RebuildAsync(_stopping);
        }
        finally { _gate.Release(); }
    }

    private async Task RefreshInBackgroundAsync()
    {
        try { await SharedRebuild(); }
        catch { /* logged by RebuildAsync, or the app is stopping; the previous snapshot is still served */ }
    }

    /// <summary>One rebuild; the caller holds <see cref="_gate"/>. Records a failure for the backoff, or clears it.</summary>
    private async Task<MarketSnapshot> RebuildAsync(CancellationToken ct)
    {
        try
        {
            var snapshot = await AnalyseAsync(ct);
            lock (_sync) _lastFailure = null;
            return snapshot;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;   // shutting down, or the worker's poll was cancelled: not a failure
        }
        catch (Exception ex)
        {
            var at = clock.GetUtcNow();
            lock (_sync) _lastFailure = (at, ex);
            log.LogError(ex, "Rebuilding the analysis failed ({Served}); requests won't try again before {RetryAt:u}",
                _snapshot is null ? "no analysis to serve yet" : "serving the previous one", at + RetryFailedAfter);
            throw;
        }
    }

    private async Task<MarketSnapshot> AnalyseAsync(CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        var now = clock.GetUtcNow();
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
        var cutoff = now.AddDays(-options.Value.HistoryDays);
        // Adverts from the boards switched on (#77). With none configured (demo data, a local copy) every stored advert counts.
        var boards = JobBoards.Configured(scope.ServiceProvider.GetServices<IJobSource>());
        var listings = await db.Listings.AsNoTracking()
            .Where(l => l.LastSeenAt >= cutoff && (boards.Count == 0 || boards.Contains(l.Source))).ToListAsync(ct);
        // Adverts from boards switched off: not analysed, but their links still lead to their former roles (#112).
        var offBoards = boards.Count == 0 ? []
            : await db.Listings.AsNoTracking().Where(l => l.LastSeenAt >= cutoff && !boards.Contains(l.Source)).ToListAsync(ct);
        var companies = await db.Companies.AsNoTracking().ToDictionaryAsync(c => c.PosterKey, ct);
        var sponsors = await db.VisaSponsors.AsNoTracking().ToDictionaryAsync(s => s.Key, ct);
        var places = await db.PlaceLocations.AsNoTracking().Where(p => p.Latitude != null && p.Longitude != null)
            .ToDictionaryAsync(p => p.Key, p => new GeoPoint(p.Latitude!.Value, p.Longitude!.Value), ct);
        // Adverts for jobs abroad stay stored but are left out of everything analysed (#83).
        var split = _overseas.Split(listings);
        log.LogInformation("Overseas: {Overseas} adverts left out", split.Overseas.Count);
        LogContractEvidence(split.Uk);
        var snapshot = MarketAnalyzer.Analyze(split.Uk, now, companies: companies.Count == 0 ? null : companies,
            sponsors: sponsors.Count == 0 ? null : sponsors, places: places) with
        {
            LiveSince = now.AddDays(-options.Value.LiveWindowDays),
        };
        snapshot = snapshot with { FormerRoles = FormerRoles.Map(split.Overseas.Concat(offBoards), snapshot.Roles) };
        snapshot = snapshot.WithAboveMarket();   // needs the live window, so after it is set
        _snapshot = snapshot;
        LogPayQuality(PayQuality.Measure(snapshot.Roles, snapshot.LiveSince));
        var withPlace = snapshot.Roles.Where(r => r.Cluster.Locations.Count > 0).ToList();
        log.LogInformation("Analysis rebuilt in {ElapsedMs} ms: {Adverts} adverts, {Roles} roles; {LocatedRoles} of {RolesWithPlace} roles with a place located",
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds, listings.Count, snapshot.Roles.Count,
            withPlace.Count(r => snapshot.IsLocated(r.Cluster)), withPlace.Count);
        return snapshot;
    }

    /// <summary>How the analysed adverts got their contract status (#114), so a change in Reed's job types shows in the log.</summary>
    private void LogContractEvidence(IReadOnlyList<JobListing> listings)
    {
        var counts = listings.GroupBy(WorkArrangements.Evidence).ToDictionary(g => g.Key, g => g.Count());
        int Count(ContractEvidence e) => counts.GetValueOrDefault(e);
        log.LogInformation("Contract terms: {FromIr35} adverts from an IR35 status, {FromDayRate} from a day rate, {FromTitleContract} from a title saying contract, {FromTitlePermanent} from a title saying permanent, {FromReed} from Reed's type ({NotContract} permanent or temporary), {FromText} from the text",
            Count(ContractEvidence.Ir35), Count(ContractEvidence.DayRate), Count(ContractEvidence.TitleContract), Count(ContractEvidence.TitlePermanent),
            Count(ContractEvidence.BoardContract) + Count(ContractEvidence.BoardNotContract), Count(ContractEvidence.BoardNotContract),
            Count(ContractEvidence.Text));
    }

    private void LogPayQuality(PayQuality q) =>
        log.LogInformation(
            "Pay data: {Adverts} live adverts state pay ({PerAnnum} per annum, {PerDay} per day, {PerHour} per hour, {Other} other, {NoPeriod} no period); " +
            "{AtOrBelow} at or below £2,000 and {Above} above; {Disagrees} state a period the size rule gets wrong; " +
            "{Mixing} of {PaidRoles} live roles with pay mix periods; {SmallEstimates} of {Estimates} estimates use fewer than {Minimum} similar roles; " +
            "{Implausible} implausible for their period, left out of statistics",
            q.AdvertsWithPay, q.PerAnnum, q.PerDay, q.PerHour, q.OtherPeriod, q.NoPeriod, q.AtOrBelowCutoff, q.AboveCutoff,
            q.PeriodDisagreesWithSize, q.RolesMixingPeriods, q.RolesWithPay, q.EstimatesBelowMinimum, q.Estimates, Pay.MinimumSample, q.Implausible);
}

/// <summary>
/// No snapshot exists and the last rebuild failed less than <see cref="MarketSnapshotService.RetryFailedAfter"/> ago:
/// thrown at once rather than waiting for the database again. <see cref="RetryAt"/> is when a request may try again.
/// </summary>
public sealed class SnapshotUnavailableException(DateTimeOffset retryAt, Exception lastFailure)
    : Exception("The analysis is temporarily unavailable: the last rebuild failed.", lastFailure)
{
    public DateTimeOffset RetryAt { get; } = retryAt;
}
