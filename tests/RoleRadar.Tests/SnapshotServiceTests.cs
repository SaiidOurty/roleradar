using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public sealed class MutableClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}

public sealed class SnapshotServiceTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly ServiceProvider _services;
    private readonly MutableClock _clock = new(Now);
    private readonly MarketSnapshotService _snapshots;

    public SnapshotServiceTests()
    {
        _connection.Open();
        _services = new ServiceCollection()
            .AddDbContext<RoleRadarDbContext>(o => o.UseSqlite(_connection))
            .BuildServiceProvider();
        using (var scope = _services.CreateScope())
            scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>().Database.EnsureCreated();
        _snapshots = new MarketSnapshotService(_services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RoleRadarOptions()), _clock, NullLogger<MarketSnapshotService>.Instance);
    }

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
    public async Task First_request_analyses_then_later_ones_reuse_the_snapshot()
    {
        await AddListingAsync("A");
        var first = await _snapshots.GetAsync();
        await AddListingAsync("B");

        Assert.Same(first, await _snapshots.GetAsync());
        Assert.Equal(1, first.Stats.TotalListings);
    }

    [Fact]
    public async Task A_stale_snapshot_is_served_at_once_and_refreshed_in_the_background()
    {
        await AddListingAsync("A");
        var first = await _snapshots.GetAsync();
        await AddListingAsync("B");
        _clock.Now += MarketSnapshotService.MaxAge;

        Assert.Same(first, await _snapshots.GetAsync());

        MarketSnapshot latest = first;
        for (var i = 0; i < 100 && ReferenceEquals(latest, first); i++)
        {
            await Task.Delay(20);
            latest = await _snapshots.GetAsync();
        }
        Assert.Equal(2, latest.Stats.TotalListings);
    }

    [Fact]
    public async Task Refresh_after_ingestion_replaces_the_snapshot()
    {
        await AddListingAsync("A");
        await _snapshots.GetAsync();
        await AddListingAsync("B");

        await _snapshots.RefreshAsync();

        Assert.Equal(2, (await _snapshots.GetAsync()).Stats.TotalListings);
    }

    public void Dispose()
    {
        _services.Dispose();
        _connection.Dispose();
    }
}
