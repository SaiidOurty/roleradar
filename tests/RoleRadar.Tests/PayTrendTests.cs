using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>
/// #118: pay over time on Insights, from the daily pay history (#92). Annual pay and day rates are kept apart; a week
/// under the minimum sample is a gap, never a figure; backfilled days never count; and a series is only shown once it
/// has 8 weekly points.
/// </summary>
public class PayTrendTests
{
    private static readonly DateOnly Monday = new(2027, 1, 4);

    private static MarketDay Day(DateOnly day, int? salaryRoles = 40, decimal median = 55_000, int? dayRoles = 12, decimal dayMedian = 500, bool backfilled = false) => new()
    {
        Day = day, LiveAdverts = 100, Backfilled = backfilled,
        SalaryRoles = salaryRoles, SalaryP25 = salaryRoles >= Pay.MinimumSample ? median - 10_000 : null,
        MedianSalary = salaryRoles >= Pay.MinimumSample ? median : null, SalaryP75 = salaryRoles >= Pay.MinimumSample ? median + 10_000 : null,
        DayRateRoles = dayRoles, DayRateP25 = dayRoles >= Pay.MinimumSample ? dayMedian - 50 : null,
        DayRateMedian = dayRoles >= Pay.MinimumSample ? dayMedian : null, DayRateP75 = dayRoles >= Pay.MinimumSample ? dayMedian + 50 : null,
    };

    private static IEnumerable<MarketDay> Weeks(int count, Func<int, MarketDay>? make = null) =>
        Enumerable.Range(0, count).Select(i => make?.Invoke(i) ?? Day(Monday.AddDays(7 * i)));

    [Fact]
    public void Each_week_uses_its_latest_recorded_day()
    {
        var trend = PayTrends.ByWeek([Day(Monday, median: 50_000), Day(Monday.AddDays(4), median: 52_000)]);

        var week = Assert.Single(trend.Weeks);
        Assert.Equal((Monday, 52_000m, 40), (week.Week, week.Annual!.Median, week.Annual.Roles));
        Assert.Equal(500m, week.DayRate!.Median);
    }

    [Fact]
    public void A_week_under_the_minimum_is_a_gap_and_the_other_kind_of_pay_is_unaffected()
    {
        var week = Assert.Single(PayTrends.ByWeek([Day(Monday, salaryRoles: 40, dayRoles: 6)]).Weeks);

        Assert.NotNull(week.Annual);
        Assert.Null(week.DayRate);
    }

    [Fact]
    public void Backfilled_days_and_days_before_pay_was_measured_never_count()
    {
        var trend = PayTrends.ByWeek([Day(Monday, backfilled: true), Day(Monday.AddDays(7), salaryRoles: null, dayRoles: null)]);

        Assert.All(trend.Weeks, w => Assert.True(w.Annual is null && w.DayRate is null));
        Assert.Equal((0, 0), (trend.AnnualPoints, trend.DayRatePoints));
    }

    [Fact]
    public void A_series_is_shown_from_eight_weekly_points()
    {
        Assert.False(PayTrends.ByWeek(Weeks(7)).ShowAnnual);
        var trend = PayTrends.ByWeek(Weeks(8));
        Assert.True(trend.ShowAnnual);
        Assert.True(trend.ShowDayRates);

        // Day rates short of points while annual pay has them: each is decided on its own.
        var mixed = PayTrends.ByWeek(Weeks(8, i => Day(Monday.AddDays(7 * i), dayRoles: i < 5 ? 3 : 12)));
        Assert.Equal((true, false, 3), (mixed.ShowAnnual, mixed.ShowDayRates, mixed.DayRatePoints));
    }

    [Fact]
    public void At_most_the_last_twelve_weeks_oldest_first()
    {
        var trend = PayTrends.ByWeek(Weeks(15).Reverse());

        Assert.Equal(12, trend.Weeks.Count);
        Assert.Equal(Monday.AddDays(7 * 3), trend.Weeks[0].Week);
    }
}
