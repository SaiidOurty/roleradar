using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Places;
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
            Listing("Python Developer", "Snake Co", description: "Django APIs for a travel platform.", firstSeenDaysAgo: 0),
        };

        var rows = MarketHistory.Measure(listings, Today, liveWindowDays: 3, Now, backfilled: false);
        var all = rows.Single(r => r.Category == MarketDay.AllCategories);
        var dotnet = rows.Single(r => r.Category == "dotnet");

        Assert.Equal(["all", "dotnet", "python"], rows.Select(r => r.Category).Order());
        Assert.Equal(3, all.LiveAdverts);
        Assert.Equal(3, all.LiveRoles);
        Assert.Equal(2, all.NewRoles);
        Assert.Equal(2, dotnet.LiveRoles);
        Assert.Equal(1, dotnet.NewRoles);
        Assert.Null(dotnet.MedianSalary);   // too few salaried roles for a median (Pay.MinimumSample, #35)
        Assert.Equal((2, (decimal?)null, (decimal?)null), (dotnet.SalaryRoles, dotnet.SalaryP25, dotnet.SalaryP75));
        Assert.Equal((0, (decimal?)null), (dotnet.DayRateRoles, dotnet.DayRateMedian));
        Assert.Equal(1, dotnet.Skills["ASP.NET Core"]);
        Assert.Equal(1, rows.Single(r => r.Category == "python").Skills["Django"]);
    }

    [Fact]
    public void A_rebuilt_day_leaves_pay_history_empty_so_trends_never_use_only_the_adverts_that_survived()
    {
        var listings = Enumerable.Range(0, 3).Select(_ => Listing(firstSeenDaysAgo: 3)).ToArray();

        var live = MarketHistory.Measure(listings, Today, liveWindowDays: 3, Now, backfilled: false).Single(r => r.Category == "dotnet");
        var rebuilt = MarketHistory.Measure(listings, Today, liveWindowDays: 3, Now, backfilled: true).Single(r => r.Category == "dotnet");

        Assert.NotNull(live.SalaryRoles);
        Assert.NotNull(live.DayRateRoles);
        Assert.Equal(
            ((int?)null, (decimal?)null, (decimal?)null, (int?)null, (decimal?)null, (decimal?)null, (decimal?)null),
            (rebuilt.SalaryRoles, rebuilt.SalaryP25, rebuilt.SalaryP75, rebuilt.DayRateRoles, rebuilt.DayRateP25, rebuilt.DayRateMedian, rebuilt.DayRateP75));
        Assert.True(rebuilt.Backfilled);
    }

    [Fact]
    public void A_past_day_ignores_adverts_first_seen_after_it_and_ones_gone_before_it()
    {
        var later = Listing(firstSeenDaysAgo: 1);
        var gone = Listing("WPF Developer", "Desk Tools", description: WpfAd, firstSeenDaysAgo: 30);
        gone.LastSeenAt = Now.AddDays(-20);

        var day = Assert.Single(MarketHistory.Measure([later, gone], Today.AddDays(-5), liveWindowDays: 3, Now, backfilled: true));

        Assert.Equal(MarketDay.AllCategories, day.Category);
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
    private readonly TestDb _store = new();
    private RoleRadarDbContext _db => _store.Context;

    private MarketHistoryService Service(DateTimeOffset now, params IJobSource[] boards) =>
        new(_db, boards, Options.Create(new RoleRadarOptions()), new FixedClock(now), OverseasPlacesData.Load(),
            NullLogger<MarketHistoryService>.Instance);

    [Fact]
    public async Task Recording_twice_a_day_keeps_one_row_and_backfills_once()
    {
        _db.Listings.Add(Listing(firstSeenDaysAgo: 2));
        await _db.SaveChangesAsync();

        await Service(Now, new Board(JobSource.Reed)).RecordAsync();
        await Service(Now.AddHours(6), new Board(JobSource.Reed)).RecordAsync();

        var rows = await _db.MarketDays.AsNoTracking().ToListAsync();
        var days = rows.Where(d => d.Category == "dotnet").OrderBy(d => d.Day).ToList();
        Assert.Equal(6, rows.Count);   // three days, each with an "all" and a ".NET" row
        Assert.Equal(3, days.Count);
        Assert.True(days[0].Backfilled);
        Assert.True(days[1].Backfilled);
        Assert.False(days[2].Backfilled);
        Assert.Equal(Now.AddHours(6), days[2].RecordedAt);
        Assert.Equal(1, days[2].Skills["ASP.NET Core"]);
    }

    [Fact]
    public async Task Adverts_abroad_are_left_out_of_the_history()   // #83
    {
        _db.Listings.Add(Listing(firstSeenDaysAgo: 0, location: "Leeds"));
        _db.Listings.Add(Listing(firstSeenDaysAgo: 0, location: "Dublin", title: "Data Engineer"));
        await _db.SaveChangesAsync();

        await Service(Now, new Board(JobSource.Reed)).RecordAsync();

        var all = await _db.MarketDays.AsNoTracking().SingleAsync(d => d.Category == "all" && !d.Backfilled);
        Assert.Equal(1, all.LiveAdverts);
        Assert.False(await _db.MarketDays.AnyAsync(d => d.Category == "data"));
    }

    [Fact]
    public async Task A_day_with_any_recorded_row_is_not_rebuilt()
    {
        // Before categories, history held "all" rows of .NET-only data; they are relabelled ".NET".
        _db.Listings.Add(Listing(firstSeenDaysAgo: 3));
        _db.MarketDays.Add(new MarketDay { Day = DateOnly.FromDateTime(Now.UtcDateTime).AddDays(-1), Category = "dotnet", RecordedAt = Now });
        await _db.SaveChangesAsync();

        await Service(Now, new Board(JobSource.Reed)).RecordAsync();

        var yesterday = DateOnly.FromDateTime(Now.UtcDateTime).AddDays(-1);
        var rows = await _db.MarketDays.AsNoTracking().ToListAsync();
        Assert.Equal(["dotnet"], rows.Where(r => r.Day == yesterday).Select(r => r.Category));
    }

    [Fact]
    public async Task Adverts_from_boards_that_are_switched_off_are_left_out()
    {
        _db.Listings.Add(Listing(firstSeenDaysAgo: 0, source: JobSource.Adzuna));
        _db.Listings.Add(Listing("WPF Developer", "Desk Tools", firstSeenDaysAgo: 0,
            description: "Maintain WPF desktop tools and SQL reporting for logistics customers with travel each month."));
        await _db.SaveChangesAsync();

        await Service(Now, new Board(JobSource.Reed), new Board(JobSource.Adzuna, configured: false)).RecordAsync();

        var today = Assert.Single(await _db.MarketDays.AsNoTracking().Where(d => d.Category == MarketDay.AllCategories).ToListAsync());
        Assert.Equal(1, today.LiveAdverts);
    }

    [Fact]
    public async Task Adverts_from_employers_own_boards_are_left_out_even_when_switched_on()   // round 4, PR 16
    {
        _db.Listings.Add(Listing(firstSeenDaysAgo: 0, poster: PosterType.DirectEmployer, source: JobSource.Greenhouse, min: 150_000, max: 160_000));
        _db.Listings.Add(Listing("WPF Developer", "Desk Tools", firstSeenDaysAgo: 0,
            description: "Maintain WPF desktop tools and SQL reporting for logistics customers with travel each month."));
        await _db.SaveChangesAsync();

        await Service(Now, new Board(JobSource.Reed), new Board(JobSource.Greenhouse)).RecordAsync();

        var today = Assert.Single(await _db.MarketDays.AsNoTracking().Where(d => d.Category == MarketDay.AllCategories).ToListAsync());
        Assert.Equal(1, today.LiveAdverts);
    }

    [Fact]
    public async Task Pay_history_is_stored_and_read_back_and_older_rows_say_it_was_not_measured()
    {
        _db.MarketDays.Add(new MarketDay
        {
            Day = DateOnly.FromDateTime(Now.UtcDateTime), Category = "dotnet", RecordedAt = Now,
            SalaryRoles = 12, SalaryP25 = 52_500, MedianSalary = 55_000, SalaryP75 = 60_000,
            DayRateRoles = 11, DayRateP25 = 450, DayRateMedian = 500, DayRateP75 = 575,
        });
        _db.MarketDays.Add(new MarketDay { Day = DateOnly.FromDateTime(Now.UtcDateTime).AddDays(-30), Category = "dotnet", RecordedAt = Now });
        await _db.SaveChangesAsync();

        var rows = await _db.MarketDays.AsNoTracking().OrderByDescending(d => d.Day).ToListAsync();

        Assert.Equal((12, 52_500m, 55_000m, 60_000m), (rows[0].SalaryRoles, rows[0].SalaryP25, rows[0].MedianSalary, rows[0].SalaryP75));
        Assert.Equal((11, 450m, 500m, 575m), (rows[0].DayRateRoles, rows[0].DayRateP25, rows[0].DayRateMedian, rows[0].DayRateP75));
        Assert.Null(rows[1].SalaryRoles);     // a row from before PR 6: not measured, not "no roles"
        Assert.Null(rows[1].DayRateRoles);
    }

    public void Dispose() => _store.Dispose();

    private sealed class Board(JobSource source, bool configured = true) : IJobSource
    {
        public JobSource Source => source;
        public bool IsConfigured => configured;
        public Task<SearchResult> SearchAsync(string keywords, string? location, CancellationToken ct) =>
            Task.FromResult(SearchResult.Empty);
    }
}
