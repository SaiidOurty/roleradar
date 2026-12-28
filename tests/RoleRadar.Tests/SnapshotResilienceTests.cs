using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// How the snapshot service behaves when rebuilds are slow, fail or are abandoned (#48): concurrent first requests share
/// one rebuild, a failure is not retried on every request, one caller leaving doesn't cancel the rebuild others wait on,
/// shutdown ends a rebuild quietly, and the warm-up builds the snapshot without delaying startup.
/// </summary>
public sealed class SnapshotResilienceTests : IDisposable
{
    private static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(15);

    private readonly TestDb _store = new();
    private readonly AdvertQueries _queries = new();
    private readonly ServiceProvider _services;
    private readonly MutableClock _clock = new(Now);
    private readonly LogRecorder _logs = new();
    private readonly Lifetime _lifetime = new();

    public SnapshotResilienceTests()
    {
        _services = new ServiceCollection()
            .AddDbContext<RoleRadarDbContext>(o => _store.Use(o.AddInterceptors(_queries)))
            .BuildServiceProvider();
    }

    private MarketSnapshotService Service() => new(_services.GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new RoleRadarOptions()), _clock, _logs.For<MarketSnapshotService>(), _lifetime);

    private int Rebuilds => _logs.Starting("Analysis rebuilt in").Count;

    private async Task AddListingAsync(string id)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
        var l = Listing(externalId: id, title: $"Senior .NET Developer {id}");
        l.FirstSeenAt = l.LastSeenAt = _clock.Now;
        db.Listings.Add(l);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Concurrent_first_requests_share_one_rebuild()
    {
        await AddListingAsync("A");
        var snapshots = Service();
        _queries.Hold();

        var requests = Enumerable.Range(0, 5).Select(_ => snapshots.GetAsync()).ToList();
        await _queries.Held.WaitAsync(TestLimit);
        _queries.Release();
        var results = await Task.WhenAll(requests).WaitAsync(TestLimit);

        Assert.Equal(1, Rebuilds);
        Assert.All(results, r => Assert.Same(results[0], r));
        Assert.Equal(1, _queries.AdvertReads);
    }

    [Fact]
    public async Task A_first_request_waiting_behind_the_workers_rebuild_uses_it_instead_of_rebuilding_again()
    {
        await AddListingAsync("A");
        var snapshots = Service();
        _queries.Hold();

        var worker = snapshots.RefreshAsync();
        await _queries.Held.WaitAsync(TestLimit);
        var request = snapshots.GetAsync();   // no snapshot yet: waits for the worker's rebuild to finish
        _queries.Release();

        Assert.Same(await worker.WaitAsync(TestLimit), await request.WaitAsync(TestLimit));
        Assert.Equal(1, Rebuilds);
    }

    [Fact]
    public async Task After_a_failed_rebuild_no_request_tries_again_until_the_backoff_has_passed()
    {
        await AddListingAsync("A");
        var snapshots = Service();
        _queries.Fail = true;

        await Assert.ThrowsAnyAsync<Exception>(() => snapshots.GetAsync());   // the first attempt meets the database error
        _queries.Fail = false;
        _clock.Now += MarketSnapshotService.RetryFailedAfter - TimeSpan.FromSeconds(1);
        var unavailable = await Assert.ThrowsAsync<SnapshotUnavailableException>(() => snapshots.GetAsync());   // fails fast

        Assert.Equal(1, _queries.AdvertReads);
        Assert.Equal(Now + MarketSnapshotService.RetryFailedAfter, unavailable.RetryAt);
        Assert.Single(_logs.Entries, e => e.Level == LogLevel.Error);

        _clock.Now += TimeSpan.FromSeconds(1);
        Assert.Equal(1, (await snapshots.GetAsync()).Stats.TotalListings);
        Assert.Equal(2, _queries.AdvertReads);
    }

    [Fact]
    public async Task A_stale_snapshot_whose_refresh_failed_is_served_without_a_new_attempt_on_every_request()
    {
        await AddListingAsync("A");
        var snapshots = Service();
        var first = await snapshots.GetAsync();
        _queries.Fail = true;
        _clock.Now += MarketSnapshotService.MaxAge;

        Assert.Same(first, await snapshots.GetAsync());   // starts a background refresh, which fails
        await WaitUntil(() => _logs.Entries.Any(e => e.Level == LogLevel.Error));
        for (var i = 0; i < 5; i++) Assert.Same(first, await snapshots.GetAsync());
        await Task.Delay(300);   // time for any refresh those requests wrongly started (a pass doesn't depend on it)

        Assert.Equal(2, _queries.AdvertReads);   // the first build and the one failed refresh
        Assert.Single(_logs.Entries, e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task One_caller_giving_up_does_not_cancel_the_rebuild_others_wait_for()
    {
        await AddListingAsync("A");
        var snapshots = Service();
        _queries.Hold();
        using var leaving = new CancellationTokenSource();

        var first = snapshots.GetAsync(leaving.Token);
        await _queries.Held.WaitAsync(TestLimit);
        var second = snapshots.GetAsync();
        await leaving.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(TestLimit));
        _queries.Release();

        Assert.Equal(1, (await second.WaitAsync(TestLimit)).Stats.TotalListings);
        Assert.Equal(1, Rebuilds);
        Assert.Equal(1, _queries.AdvertReads);   // the second caller got the first one's rebuild, not one of its own
        Assert.DoesNotContain(_logs.Entries, e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task The_worker_refresh_always_rebuilds_even_during_the_backoff()
    {
        await AddListingAsync("A");
        var snapshots = Service();
        _queries.Fail = true;
        await Assert.ThrowsAnyAsync<Exception>(() => snapshots.GetAsync());
        _queries.Fail = false;

        Assert.Equal(1, (await snapshots.RefreshAsync()).Stats.TotalListings);
        Assert.NotNull(await snapshots.GetAsync());   // a success ends the backoff
        Assert.Equal(1, Rebuilds);
    }

    [Fact]
    public async Task Shutting_down_ends_a_rebuild_without_logging_an_error()
    {
        await AddListingAsync("A");
        var snapshots = Service();
        _queries.Hold();

        var waiting = snapshots.GetAsync();
        await _queries.Held.WaitAsync(TestLimit);
        _lifetime.Stop();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(TestLimit));
        Assert.DoesNotContain(_logs.Entries, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task The_warm_up_builds_the_snapshot_without_delaying_startup()
    {
        await AddListingAsync("A");
        var snapshots = Service();
        var readiness = new StartupReadiness(ready: false);
        using var warmUp = new SnapshotWarmUp(snapshots, readiness, _logs.For<SnapshotWarmUp>());
        _queries.Hold();

        await warmUp.StartAsync(CancellationToken.None).WaitAsync(TestLimit);   // returns while the rebuild is held
        await _queries.Held.WaitAsync(TestLimit);
        Assert.Equal(0, Rebuilds);
        Assert.False(readiness.IsReady);   // /health stays 503 while the analysis loads (round 4, PR 08)
        _queries.Release();
        await warmUp.ExecuteTask!.WaitAsync(TestLimit);

        Assert.Equal(1, Rebuilds);
        Assert.True(readiness.IsReady);
        await snapshots.GetAsync();   // no request had to build it
        Assert.Equal(1, Rebuilds);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TestLimit;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "timed out waiting");
            await Task.Delay(10);
        }
    }

    public void Dispose()
    {
        _queries.Release();
        _services.Dispose();
        _store.Dispose();
    }

    /// <summary>Counts reads of the adverts table (one per rebuild), and can hold them back or make them fail.</summary>
    private sealed class AdvertQueries : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource? _release;
        private int _reads;

        /// <summary>A read of the adverts table, as SQLite (<c>FROM "listings"</c>) or PostgreSQL (<c>FROM listings</c>) writes it.</summary>
        private static readonly Regex AdvertRead = new("""^SELECT\b[\s\S]*\bFROM "?listings"?\s""", RegexOptions.Compiled);

        public int AdvertReads => Volatile.Read(ref _reads);
        public volatile bool Fail;
        public Task Held => _held.Task;

        public void Hold() => _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Release() => _release?.TrySetResult();

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
        {
            if (AdvertRead.IsMatch(command.CommandText))
            {
                Interlocked.Increment(ref _reads);
                if (_release is { } release)
                {
                    _held.TrySetResult();
                    await release.Task.WaitAsync(ct);   // a cancelled rebuild stops waiting, as a real query would
                }
                if (Fail) throw new InvalidOperationException("database unavailable (test)");
            }
            return result;
        }
    }

    private sealed class Lifetime : IHostApplicationLifetime
    {
        private readonly CancellationTokenSource _stopping = new();
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => _stopping.Token;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() => _stopping.Cancel();
        public void Stop() => _stopping.Cancel();
    }
}
