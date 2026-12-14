using System.Diagnostics;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Ingestion;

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

    /// <summary>
    /// Re-analyses the stored listings and swaps in the result. One analysis runs at a time. Each one logs how long it
    /// took and how much it analysed, whatever asked for it.
    /// </summary>
    public async Task<MarketSnapshot> RefreshAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var started = Stopwatch.GetTimestamp();
            var now = clock.GetUtcNow();
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            var cutoff = now.AddDays(-options.Value.HistoryDays);
            var listings = await db.Listings.AsNoTracking().Where(l => l.LastSeenAt >= cutoff).ToListAsync(ct);
            var companies = await db.Companies.AsNoTracking().ToDictionaryAsync(c => c.PosterKey, ct);
            var sponsors = await db.VisaSponsors.AsNoTracking().ToDictionaryAsync(s => s.Key, ct);
            var places = await db.PlaceLocations.AsNoTracking().Where(p => p.Latitude != null && p.Longitude != null)
                .ToDictionaryAsync(p => p.Key, p => new GeoPoint(p.Latitude!.Value, p.Longitude!.Value), ct);
            var snapshot = MarketAnalyzer.Analyze(listings, now, companies: companies.Count == 0 ? null : companies,
                sponsors: sponsors.Count == 0 ? null : sponsors) with
            {
                LiveSince = now.AddDays(-options.Value.LiveWindowDays),
                Places = places,
            };
            _snapshot = snapshot;
            var withPlace = snapshot.Roles.Where(r => r.Cluster.Locations.Count > 0).ToList();
            log.LogInformation("Analysis rebuilt in {ElapsedMs} ms: {Adverts} adverts, {Roles} roles; {LocatedRoles} of {RolesWithPlace} roles with a place located",
                (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds, listings.Count, snapshot.Roles.Count,
                withPlace.Count(r => snapshot.IsLocated(r.Cluster)), withPlace.Count);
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
}
