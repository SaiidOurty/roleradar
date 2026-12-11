using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Sources;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class MarketHistoryTests
{
    private const string WpfAd =
        "A software house in the north is hiring an engineer to maintain WPF desktop tools and SQL reporting " +
        "for logistics customers, with on-call support and travel to client sites each month.";

    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    [Fact]
    public void A_day_counts_adverts_live_at_its_end_and_roles_first_seen_on_it()
    {
        var listings = new[]
        {
            Listing(firstSeenDaysAgo: 0),                                   // new today
            Listing("WPF Developer", "Desk Tools", description: WpfAd, firstSeenDaysAgo: 10),
        };

        var day = MarketHistory.Measure(listings, Today, liveWindowDays: 3, Now, backfilled: false);

        Assert.Equal(2, day.LiveAdverts);
        Assert.Equal(2, day.LiveRoles);
        Assert.Equal(1, day.NewRoles);
        Assert.Equal(65_000, day.MedianSalary);
        Assert.Equal(1, day.Skills["ASP.NET Core"]);
    }

    [Fact]
    public void A_past_day_ignores_adverts_first_seen_after_it_and_ones_gone_before_it()
    {
        var later = Listing(firstSeenDaysAgo: 1);
        var gone = Listing("WPF Developer", "Desk Tools", description: WpfAd, firstSeenDaysAgo: 30);
        gone.LastSeenAt = Now.AddDays(-20);

        var day = MarketHistory.Measure([later, gone], Today.AddDays(-5), liveWindowDays: 3, Now, backfilled: true);

        Assert.Equal(0, day.LiveAdverts);
        Assert.True(day.Backfilled);
    }

    [Fact]
    public void Backfill_covers_days_from_the_first_advert_to_yesterday_that_are_missing()
    {
        var listings = new[] { Listing(firstSeenDaysAgo: 4) };
        var recorded = new HashSet<DateOnly> { Today.AddDays(-2) };

        var days = MarketHistory.DaysToBackfill(listings, Today, recorded, maxDays: 120);

        Assert.Equal([Today.AddDays(-4), Today.AddDays(-3), Today.AddDays(-1)], days);
    }

    [Fact]
    public void Backfill_is_capped_at_the_history_window()
    {
        var listings = new[] { Listing(firstSeenDaysAgo: 400) };

        var days = MarketHistory.DaysToBackfill(listings, Today, new HashSet<DateOnly>(), maxDays: 120);

        Assert.Equal(120, days.Count);
        Assert.Equal(Today.AddDays(-120), days[0]);
    }
}

public sealed class MarketHistoryServiceTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly RoleRadarDbContext _db;

    public MarketHistoryServiceTests()
    {
        _connection.Open();
        _db = new RoleRadarDbContext(new DbContextOptionsBuilder<RoleRadarDbContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
    }

    private MarketHistoryService Service(DateTimeOffset now, params IJobSource[] boards) =>
        new(_db, boards, Options.Create(new RoleRadarOptions()), new FixedClock(now), NullLogger<MarketHistoryService>.Instance);

    [Fact]
    public async Task Recording_twice_a_day_keeps_one_row_and_backfills_once()
    {
        _db.Listings.Add(Listing(firstSeenDaysAgo: 2));
        await _db.SaveChangesAsync();

        await Service(Now, new Board(JobSource.Reed)).RecordAsync();
        await Service(Now.AddHours(6), new Board(JobSource.Reed)).RecordAsync();

        var days = await _db.MarketDays.AsNoTracking().OrderBy(d => d.Day).ToListAsync();
        Assert.Equal(3, days.Count);
        Assert.True(days[0].Backfilled);
        Assert.True(days[1].Backfilled);
        Assert.False(days[2].Backfilled);
        Assert.Equal(Now.AddHours(6), days[2].RecordedAt);
        Assert.Equal(1, days[2].Skills["ASP.NET Core"]);
    }

    [Fact]
    public async Task Adverts_from_boards_that_are_switched_off_are_left_out()
    {
        _db.Listings.Add(Listing(firstSeenDaysAgo: 0, source: JobSource.Adzuna));
        _db.Listings.Add(Listing("WPF Developer", "Desk Tools", firstSeenDaysAgo: 0,
            description: "Maintain WPF desktop tools and SQL reporting for logistics customers with travel each month."));
        await _db.SaveChangesAsync();

        await Service(Now, new Board(JobSource.Reed), new Board(JobSource.Adzuna, configured: false)).RecordAsync();

        var today = Assert.Single(await _db.MarketDays.AsNoTracking().ToListAsync());
        Assert.Equal(1, today.LiveAdverts);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private sealed class Board(JobSource source, bool configured = true) : IJobSource
    {
        public JobSource Source => source;
        public bool IsConfigured => configured;
        public Task<IReadOnlyList<JobListing>> SearchAsync(string keywords, string? location, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<JobListing>>([]);
    }
}
