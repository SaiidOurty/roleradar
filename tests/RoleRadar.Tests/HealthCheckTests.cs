using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Sources;
using RoleRadar.Web.Health;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// The checks behind /health/details. With the default 6-hourly polling, data goes stale after 13 hours
/// (two intervals plus an hour).
/// </summary>
public sealed class HealthCheckTests : IDisposable
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(13);
    private readonly TestDb _store = new();

    [Fact]
    public void Data_goes_stale_after_two_polling_intervals_and_an_hour() =>
        Assert.Equal(StaleAfter, IngestionFreshnessCheck.StaleAfter(new RoleRadarOptions().IngestEveryHours));

    [Fact]
    public async Task Fresh_data_is_healthy()
    {
        await RunsAsync((IngestionOutcome.Complete, 2));

        var result = await FreshnessAsync();

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal("Last data 2 h 0 min ago.", result.Description);
        Assert.Equal("Complete", result.Data["latestOutcome"]);
        Assert.Equal("2026-12-10T07:00:00.0000000Z", result.Data["lastDataAt"]);
    }

    [Theory]
    [InlineData(IngestionOutcome.Partial)]
    [InlineData(IngestionOutcome.Failed)]
    public async Task Fresh_data_but_a_latest_fetch_that_went_wrong_is_degraded(IngestionOutcome latest)
    {
        await RunsAsync((IngestionOutcome.Complete, 7), (latest, 1));

        var result = await FreshnessAsync();

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Equal($"The latest fetch was {latest}; the last data arrived {(latest == IngestionOutcome.Partial ? "1 h 0 min" : "7 h 0 min")} ago.",
            result.Description);
        Assert.Equal(latest.ToString(), result.Data["latestOutcome"]);
    }

    [Fact]
    public async Task Fourteen_hours_without_new_data_is_unhealthy()
    {
        await RunsAsync((IngestionOutcome.Complete, 14), (IngestionOutcome.Failed, 8), (IngestionOutcome.Failed, 2));

        var result = await FreshnessAsync();

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("No new data for 14 h 0 min; it should arrive every 6 h.", result.Description);
        Assert.Equal(14.0, result.Data["hoursSinceLastData"]);
    }

    [Theory]
    [InlineData(0, HealthStatus.Healthy)]      // exactly at the limit still counts as fresh
    [InlineData(1, HealthStatus.Unhealthy)]    // a second over does not
    public async Task The_limit_is_exact(int secondsOver, HealthStatus expected)
    {
        await RunAtAsync(IngestionOutcome.Complete, Now - StaleAfter - TimeSpan.FromSeconds(secondsOver));

        Assert.Equal(expected, (await FreshnessAsync()).Status);
    }

    [Theory]
    [InlineData(1, HealthStatus.Healthy)]
    [InlineData(13, HealthStatus.Healthy)]
    [InlineData(14, HealthStatus.Unhealthy)]
    public async Task Before_any_data_the_first_fetch_gets_the_same_grace(int hoursSinceStart, HealthStatus expected)
    {
        var result = await FreshnessAsync(startedHoursAgo: hoursSinceStart);

        Assert.Equal(expected, result.Status);
        Assert.Contains($"started {hoursSinceStart} h 0 min ago", result.Description);
        Assert.Equal("none", result.Data["latestOutcome"]);
    }

    [Fact]
    public async Task Failed_runs_alone_never_count_as_data()
    {
        await RunsAsync((IngestionOutcome.Failed, 3), (IngestionOutcome.Failed, 1));

        var result = await FreshnessAsync(startedHoursAgo: 20);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("No fetch has brought in data since the app started 20 h 0 min ago.", result.Description);
    }

    [Fact]
    public async Task With_no_job_board_configured_demo_data_is_healthy()
    {
        await RunsAsync((IngestionOutcome.Failed, 100));

        var result = await FreshnessAsync(boardConfigured: false, startedHoursAgo: 200);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Contains("demo data", result.Description);
    }

    [Theory]
    [InlineData(6, HealthStatus.Healthy)]      // stale after 13 h
    [InlineData(1, HealthStatus.Unhealthy)]    // stale after 3 h
    public async Task The_polling_interval_comes_from_the_settings(double ingestEveryHours, HealthStatus expected)
    {
        await RunsAsync((IngestionOutcome.Complete, 4));

        var result = await FreshnessAsync(ingestEveryHours: ingestEveryHours);

        Assert.Equal(expected, result.Status);
        Assert.Equal(2 * ingestEveryHours + 1, result.Data["staleAfterHours"]);
    }

    [Fact]
    public async Task Runs_recorded_before_search_counts_existed_still_count_as_data()
    {
        // As the AddIngestionRunOutcome migration left them: Complete, with every count zero.
        _store.Context.IngestionRuns.Add(new IngestionRun
        {
            StartedAt = Now.AddHours(-3), FinishedAt = Now.AddHours(-3).AddMinutes(4), Fetched = 4000, Sources = "Reed",
            Outcome = IngestionOutcome.Complete, SearchesSucceeded = 0, SearchesFailed = 0, Retries = 0,
        });
        await _store.Context.SaveChangesAsync();

        var result = await FreshnessAsync();

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal("Last data 2 h 56 min ago.", result.Description);
    }

    [Fact]
    public async Task A_run_without_a_finish_time_is_dated_by_its_start()
    {
        _store.Context.IngestionRuns.Add(new IngestionRun { StartedAt = Now.AddHours(-5), Outcome = IngestionOutcome.Complete });
        await _store.Context.SaveChangesAsync();

        Assert.Equal("Last data 5 h 0 min ago.", (await FreshnessAsync()).Description);
    }

    [Fact]
    public async Task A_reachable_database_is_healthy()
    {
        var result = await new DatabaseHealthCheck(_store.NewContext()).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task An_unreachable_database_is_unhealthy()
    {
        // Nothing listens on port 1, so the connection is refused at once.
        await using var db = new RoleRadarDbContext(new DbContextOptionsBuilder<RoleRadarDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=3").Options);

        var result = await new DatabaseHealthCheck(db).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Equal("Cannot reach the database.", result.Description);
    }

    [Theory]
    [InlineData(0, "0 min")]
    [InlineData(59 * 60, "59 min")]
    [InlineData(3600 + 10 * 60, "1 h 10 min")]
    [InlineData(23 * 3600 + 59 * 60, "23 h 59 min")]
    [InlineData(3 * 86400 + 4 * 3600, "3 d 4 h")]
    public void Elapsed_time_reads_naturally(int seconds, string expected) =>
        Assert.Equal(expected, IngestionFreshnessCheck.Elapsed(TimeSpan.FromSeconds(seconds)));

    private async Task<HealthCheckResult> FreshnessAsync(bool boardConfigured = true, int startedHoursAgo = 30, double ingestEveryHours = 6)
    {
        var db = _store.NewContext();
        var options = Options.Create(new RoleRadarOptions { IngestEveryHours = ingestEveryHours });
        var clock = new FixedClock(Now);
        var ingestion = new IngestionService([new Board(boardConfigured)],
            new PostcodeTowns(new HttpClient(), new PostcodeCache(), NullLogger<PostcodeTowns>.Instance),
            new ListingStore(db), db, options, clock, NullLogger<IngestionService>.Instance);
        return await new IngestionFreshnessCheck(db, ingestion, options, new AppStartTime(Now.AddHours(-startedHoursAgo)), clock)
            .CheckHealthAsync(new HealthCheckContext());
    }

    /// <summary>Runs in the order given (oldest first), each finished this many hours before now.</summary>
    private async Task RunsAsync(params (IngestionOutcome Outcome, int HoursAgo)[] runs)
    {
        foreach (var (outcome, hoursAgo) in runs) await RunAtAsync(outcome, Now.AddHours(-hoursAgo));
    }

    private async Task RunAtAsync(IngestionOutcome outcome, DateTimeOffset finishedAt)
    {
        _store.Context.IngestionRuns.Add(new IngestionRun
        {
            StartedAt = finishedAt.AddMinutes(-15), FinishedAt = finishedAt, Sources = "Reed", Outcome = outcome,
            SearchesSucceeded = outcome == IngestionOutcome.Failed ? 0 : 48, SearchesFailed = outcome == IngestionOutcome.Complete ? 0 : 3,
        });
        await _store.Context.SaveChangesAsync();
    }

    private sealed class Board(bool configured) : IJobSource
    {
        public JobSource Source => JobSource.Reed;
        public bool IsConfigured => configured;
        public Task<SearchResult> SearchAsync(string keywords, string? location, CancellationToken ct) => Task.FromResult(SearchResult.Empty);
    }

    public void Dispose() => _store.Dispose();
}
