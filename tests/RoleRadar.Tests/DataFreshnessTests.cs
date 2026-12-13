using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// The freshness rule on its own: no database, every input given. With 6-hourly polling, data goes stale after 13 hours
/// (two intervals plus an hour).
/// </summary>
public class DataFreshnessTests
{
    private static readonly TimeSpan SixHours = TimeSpan.FromHours(6);

    private static Freshness Assess(LatestFetch latest, double? dataHoursAgo, double startedHoursAgo = 30, bool configured = true,
        TimeSpan? pollEvery = null) =>
        DataFreshness.Assess(configured, latest, dataHoursAgo is { } h ? Now.AddHours(-h) : null, Now.AddHours(-startedHoursAgo), Now,
            pollEvery ?? SixHours);

    [Theory]
    [InlineData(6, 13)]
    [InlineData(1, 3)]
    [InlineData(0.25, 1.5)]
    [InlineData(168, 337)]
    public void Data_goes_stale_after_two_polling_intervals_and_an_hour(double pollHours, double staleHours) =>
        Assert.Equal(TimeSpan.FromHours(staleHours), DataFreshness.StaleAfter(TimeSpan.FromHours(pollHours)));

    [Fact]
    public void Fresh_data_from_a_complete_fetch_is_ok()
    {
        var f = Assess(LatestFetch.Complete, dataHoursAgo: 2);

        Assert.Equal((FreshnessReason.Fresh, FreshnessLevel.Ok), (f.Reason, f.Level));
        Assert.Equal(TimeSpan.FromHours(2), f.Age);
        Assert.Equal(TimeSpan.FromHours(13), f.StaleAfter);
        Assert.Equal(SixHours, f.PollEvery);
    }

    [Fact]
    public void Fresh_data_after_an_incomplete_fetch_is_a_warning()
    {
        var f = Assess(LatestFetch.Incomplete, dataHoursAgo: 7);

        Assert.Equal((FreshnessReason.LatestFetchIncomplete, FreshnessLevel.Warning), (f.Reason, f.Level));
    }

    [Theory]
    [InlineData(LatestFetch.Complete)]
    [InlineData(LatestFetch.Incomplete)]
    public void Stale_data_is_failing_however_the_latest_fetch_went(LatestFetch latest)
    {
        var f = Assess(latest, dataHoursAgo: 14);

        Assert.Equal((FreshnessReason.Stale, FreshnessLevel.Failing), (f.Reason, f.Level));
    }

    [Fact]
    public void The_limit_is_exact()
    {
        var limit = TimeSpan.FromHours(13);
        var atLimit = DataFreshness.Assess(true, LatestFetch.Complete, Now - limit, Now.AddDays(-2), Now, SixHours);
        var justOver = DataFreshness.Assess(true, LatestFetch.Complete, Now - limit - TimeSpan.FromTicks(1), Now.AddDays(-2), Now, SixHours);

        Assert.Equal(FreshnessReason.Fresh, atLimit.Reason);
        Assert.Equal(FreshnessReason.Stale, justOver.Reason);
    }

    [Theory]
    [InlineData(0, FreshnessReason.WaitingForFirstFetch)]
    [InlineData(13 * 3600, FreshnessReason.WaitingForFirstFetch)]
    [InlineData(13 * 3600 + 1, FreshnessReason.NoDataSinceStart)]
    public void Before_any_data_the_first_fetch_gets_one_stale_period(int startedSecondsAgo, FreshnessReason expected)
    {
        var sinceStart = TimeSpan.FromSeconds(startedSecondsAgo);
        var f = DataFreshness.Assess(true, LatestFetch.None, null, Now - sinceStart, Now, SixHours);

        Assert.Equal(expected, f.Reason);
        Assert.Null(f.Age);
        Assert.Equal(sinceStart, f.SinceStart);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(13 * 3600)]
    public void A_failed_first_fetch_within_the_grace_period_is_a_warning(int startedSecondsAgo)
    {
        var f = DataFreshness.Assess(true, LatestFetch.Incomplete, null, Now - TimeSpan.FromSeconds(startedSecondsAgo), Now, SixHours);

        Assert.Equal((FreshnessReason.FirstFetchFailed, FreshnessLevel.Warning), (f.Reason, f.Level));
    }

    [Fact]
    public void After_the_grace_period_no_data_is_failing_whether_or_not_fetches_ran()
    {
        var started = Now - TimeSpan.FromHours(13) - TimeSpan.FromSeconds(1);

        foreach (var latest in new[] { LatestFetch.None, LatestFetch.Incomplete })
        {
            var f = DataFreshness.Assess(true, latest, null, started, Now, SixHours);
            Assert.Equal((FreshnessReason.NoDataSinceStart, FreshnessLevel.Failing), (f.Reason, f.Level));
        }
    }

    [Theory]
    [InlineData(LatestFetch.None, null)]
    [InlineData(LatestFetch.Incomplete, 500.0)]
    public void With_no_job_board_configured_nothing_else_matters(LatestFetch latest, double? dataHoursAgo)
    {
        var f = Assess(latest, dataHoursAgo, startedHoursAgo: 1000, configured: false);

        Assert.Equal((FreshnessReason.NoSourceConfigured, FreshnessLevel.Ok), (f.Reason, f.Level));
    }

    [Fact]
    public void The_polling_interval_sets_the_limit()
    {
        Assert.Equal(FreshnessReason.Fresh, Assess(LatestFetch.Complete, dataHoursAgo: 4).Reason);
        Assert.Equal(FreshnessReason.Stale, Assess(LatestFetch.Complete, dataHoursAgo: 4, pollEvery: TimeSpan.FromHours(1)).Reason);
    }

    [Fact]
    public void Data_from_a_clock_ahead_counts_as_fresh() =>
        Assert.Equal(FreshnessReason.Fresh, Assess(LatestFetch.Complete, dataHoursAgo: -0.5).Reason);
}
