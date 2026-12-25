using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Places;
using RoleRadar.Infrastructure.Sources;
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
    private readonly TestDb _store = new();
    private readonly ServiceProvider _services;
    private readonly MutableClock _clock = new(Now);
    private readonly MarketSnapshotService _snapshots;

    public SnapshotServiceTests()
    {
        _services = new ServiceCollection()
            .AddDbContext<RoleRadarDbContext>(o => _store.Use(o))
            .BuildServiceProvider();
        _snapshots = new MarketSnapshotService(_services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RoleRadarOptions()), _clock, NullLogger<MarketSnapshotService>.Instance);
    }

    private async Task AddListingAsync(string id, string location = "Cambridge", string? title = null)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
        var l = Listing(externalId: id, title: title ?? $"Senior .NET Developer {id}", location: location);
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
    public async Task Each_rebuild_logs_its_duration_and_how_many_adverts_and_roles_it_analysed()
    {
        await AddListingAsync("A");
        await AddListingAsync("B");
        var logs = new LogRecorder();
        var snapshots = new MarketSnapshotService(_services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RoleRadarOptions()), _clock, logs.For<MarketSnapshotService>());

        var snapshot = await snapshots.RefreshAsync();

        var rebuilt = Assert.Single(logs.Starting("Analysis rebuilt in"));
        Assert.Equal(2, rebuilt["Adverts"]);
        Assert.Equal(snapshot.Roles.Count, rebuilt["Roles"]);
        Assert.True(snapshot.Roles.Count > 0);
        Assert.IsType<long>(rebuilt["ElapsedMs"]);
    }

    [Fact]
    public async Task Adverts_abroad_stay_stored_but_are_left_out_of_the_snapshot_and_counted_in_the_log()   // #83
    {
        await AddListingAsync("A", "Cambridge", "Senior .NET Developer");
        await AddListingAsync("B", "Zurich, Switzerland", "Senior .NET Developer - Zurich");
        await AddListingAsync("C", "Dublin", "Data Engineer");
        var logs = new LogRecorder();
        var snapshots = new MarketSnapshotService(_services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RoleRadarOptions()), _clock, logs.For<MarketSnapshotService>());

        var snapshot = await snapshots.RefreshAsync();

        Assert.Equal(["A"], snapshot.Roles.SelectMany(r => r.Cluster.Listings).Select(l => l.ExternalId));
        Assert.Equal(2, Assert.Single(logs.Starting("Overseas:"))["Overseas"]);
        using var scope = _services.CreateScope();
        Assert.Equal(3, await scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>().Listings.CountAsync());   // still stored
    }

    [Fact]
    public async Task A_link_to_an_advert_abroad_opens_the_role_of_its_uk_clustermate()   // #112
    {
        await AddListingAsync("UK", "Abingdon", ".NET Software Engineer");
        await AddListingAsync("USA", "Boston, USA", ".NET Software Engineer");
        var snapshots = new MarketSnapshotService(_services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RoleRadarOptions()), _clock, new LogRecorder().For<MarketSnapshotService>());

        var snapshot = await snapshots.RefreshAsync();

        var abroad = snapshot.Find("reed-USA");
        Assert.NotNull(abroad);
        Assert.Equal(["UK"], abroad.Cluster.Listings.Select(l => l.ExternalId));
        Assert.True(snapshot.FoundThroughExcludedAdvert("reed-USA"));
    }

    [Fact]
    public async Task Each_rebuild_logs_where_the_adverts_contract_status_came_from()   // #114
    {
        using (var scope = _services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            JobListing Advert(string id, string? type, string text, string? period = null, decimal pay = 50_000, string? title = null)
            {
                var l = Listing(externalId: id, title: title ?? $"Engineer {id}", description: text, min: pay, max: pay);
                l.ContractType = type;
                l.SalaryType = period;
                l.FirstSeenAt = l.LastSeenAt = _clock.Now;
                return l;
            }
            db.Listings.AddRange(
                Advert("A", "contract", "Build APIs."),
                Advert("B", "permanent", "Contract role."),
                Advert("C", null, "Contract role."),
                Advert("D", null, "Build APIs.", "per day", 500),
                Advert("E", null, "Inside IR35."),
                Advert("F", null, "Build APIs.", "per hour", 30),
                Advert("G", "permanent", "Build APIs.", title: "Contract Platform Engineer G"),
                Advert("H", "contract", "Build APIs.", title: "Platform Engineer H - Permanent"));
            await db.SaveChangesAsync();
        }
        var logs = new LogRecorder();
        var snapshots = new MarketSnapshotService(_services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RoleRadarOptions()), _clock, logs.For<MarketSnapshotService>());

        await snapshots.RefreshAsync();

        var line = Assert.Single(logs.Starting("Contract terms:"));
        Assert.Equal(2, line["FromReed"]);       // A contract, B permanent
        Assert.Equal(1, line["NotContract"]);    // B
        Assert.Equal(1, line["FromText"]);
        Assert.Equal(1, line["FromDayRate"]);
        Assert.Equal(1, line["FromIr35"]);
        Assert.Equal(1, line["FromTitleContract"]);
        Assert.Equal(1, line["FromTitlePermanent"]);
    }

    [Fact]
    public async Task The_snapshot_carries_the_located_places_and_the_rebuild_logs_how_many_roles_have_one()
    {
        await AddListingAsync("A", "Cambridge", "Senior .NET Developer");
        await AddListingAsync("B", "Gloucestershire", "Data Engineer");   // a different role
        using (var scope = _services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            db.PlaceLocations.AddRange(
                new PlaceLocationRecord { Key = "cambridge", Name = "Cambridge", Latitude = 52.2, Longitude = 0.12, Outcome = PlaceOutcome.Town, Version = "1.a", CheckedAt = Now },
                new PlaceLocationRecord { Key = "gloucestershire", Name = "Gloucestershire", Outcome = PlaceOutcome.TooBroad, Version = "1.a", CheckedAt = Now });
            await db.SaveChangesAsync();
        }
        var logs = new LogRecorder();
        var snapshots = new MarketSnapshotService(_services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RoleRadarOptions()), _clock, logs.For<MarketSnapshotService>());

        var snapshot = await snapshots.RefreshAsync();

        Assert.Equal(new GeoPoint(52.2, 0.12), snapshot.PointOf("Cambridge"));
        Assert.Null(snapshot.PointOf("Gloucestershire"));
        Assert.Single(snapshot.Places);
        Assert.Equal(2, snapshot.Roles.Count);
        var rebuilt = Assert.Single(logs.Starting("Analysis rebuilt in"));
        Assert.Equal((1, 2), ((int)rebuilt["LocatedRoles"]!, (int)rebuilt["RolesWithPlace"]!));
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

    [Fact]
    public async Task Each_rebuild_logs_how_live_pay_is_stated()
    {
        await AddListingAsync("A");
        var logs = new LogRecorder();
        var snapshots = new MarketSnapshotService(_services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RoleRadarOptions()), _clock, logs.For<MarketSnapshotService>());

        await snapshots.RefreshAsync();

        var pay = Assert.Single(logs.Starting("Pay data:"));
        Assert.Equal(1, pay["Adverts"]);
        Assert.Equal(1, pay["NoPeriod"]);
        Assert.Equal(0, pay["PerAnnum"]);
        Assert.Equal(1, pay["PaidRoles"]);
        Assert.Equal(Pay.MinimumSample, pay["Minimum"]);
        Assert.Equal(0, pay["Implausible"]);
    }

    private sealed class Board(JobSource source, bool configured) : IJobSource
    {
        public JobSource Source => source;
        public bool IsConfigured => configured;
        public Task<SearchResult> SearchAsync(string keywords, string? location, CancellationToken ct) => throw new NotSupportedException();
    }

    private async Task<MarketSnapshot> AnalyseWithBoardsAsync(IngestionOutcome lastRun, params IJobSource[] boards)
    {
        var services = new ServiceCollection().AddDbContext<RoleRadarDbContext>(o => _store.Use(o));
        foreach (var board in boards) services.AddSingleton(board);
        await using var provider = services.BuildServiceProvider();
        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            var reed = Listing(externalId: "R", title: "Senior .NET Developer");
            var adzuna = Listing(externalId: "Z", title: "Data Engineer", source: JobSource.Adzuna);
            foreach (var l in new[] { reed, adzuna }) l.FirstSeenAt = l.LastSeenAt = _clock.Now;
            db.Listings.AddRange(reed, adzuna);
            db.IngestionRuns.Add(new IngestionRun { StartedAt = _clock.Now, FinishedAt = _clock.Now, Outcome = lastRun });
            await db.SaveChangesAsync();
        }
        var snapshots = new MarketSnapshotService(provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new RoleRadarOptions()), _clock, NullLogger<MarketSnapshotService>.Instance);
        return await snapshots.RefreshAsync();
    }

    private static IEnumerable<JobSource> BoardsIn(MarketSnapshot snapshot) =>
        snapshot.Roles.SelectMany(r => r.Cluster.Listings).Select(l => l.Source).Distinct().Order();

    [Theory]
    [InlineData(IngestionOutcome.Complete)]
    [InlineData(IngestionOutcome.Partial)]
    [InlineData(IngestionOutcome.Failed)]
    public async Task Only_configured_boards_are_analysed_however_the_last_poll_went(IngestionOutcome lastRun)
    {
        var snapshot = await AnalyseWithBoardsAsync(lastRun, new Board(JobSource.Reed, true), new Board(JobSource.Adzuna, false));

        Assert.Equal([JobSource.Reed], BoardsIn(snapshot));
    }

    [Fact]
    public async Task With_no_board_configured_every_stored_advert_is_analysed()
    {
        var snapshot = await AnalyseWithBoardsAsync(IngestionOutcome.Failed, new Board(JobSource.Reed, false), new Board(JobSource.Adzuna, false));

        Assert.Equal([JobSource.Reed, JobSource.Adzuna], BoardsIn(snapshot));
    }

    public void Dispose()
    {
        _services.Dispose();
        _store.Dispose();
    }
}
