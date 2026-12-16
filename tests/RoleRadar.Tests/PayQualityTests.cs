using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class PayQualityTests
{
    private static readonly DateTimeOffset LiveSince = Now.AddDays(-3);

    private static JobListing Advert(decimal? min, decimal? max, string? period, int lastSeenDaysAgo = 0)
    {
        var advert = Listing(min: min, max: max);
        advert.SalaryType = period;
        advert.LastSeenAt = Now.AddDays(-lastSeenDaysAgo);
        return advert;
    }

    private static RoleView Estimated(int sampleSize) =>
        Role(Advert(null, null, null)) with { EstimatedSalary = new SalaryEstimate(50_000, 55_000, 60_000, sampleSize) };

    [Fact]
    public void Counts_live_adverts_by_stated_period_and_by_the_size_rule()
    {
        var roles = new[]
        {
            Role(Advert(60_000, 70_000, "per annum")),
            Role(Advert(500, 600, "per day")),
            Role(Advert(40, 50, "per hour")),
            Role(Advert(60_000, 70_000, null)),
            Role(Advert(3_000, 3_000, "per week")),
            Role(Advert(null, null, null)),
        };

        var quality = PayQuality.Measure(roles, LiveSince);

        Assert.Equal(5, quality.AdvertsWithPay);
        Assert.Equal(1, quality.PerAnnum);
        Assert.Equal(1, quality.PerDay);
        Assert.Equal(1, quality.PerHour);
        Assert.Equal(1, quality.OtherPeriod);
        Assert.Equal(1, quality.NoPeriod);
        Assert.Equal(2, quality.AtOrBelowCutoff);
        Assert.Equal(3, quality.AboveCutoff);
    }

    [Theory]
    [InlineData(1_500, 1_800, "per annum", true)]
    [InlineData(2_500, 3_000, "per day", true)]
    [InlineData(2_500, 3_000, "per hour", true)]
    [InlineData(60_000, 70_000, "per annum", false)]
    [InlineData(500, 600, "per day", false)]
    [InlineData(1_500, 1_800, null, false)]
    public void Counts_a_stated_period_the_size_rule_would_get_wrong(int min, int max, string? period, bool disagrees)
    {
        var quality = PayQuality.Measure([Role(Advert(min, max, period))], LiveSince);

        Assert.Equal(disagrees ? 1 : 0, quality.PeriodDisagreesWithSize);
    }

    [Fact]
    public void Counts_roles_whose_adverts_state_different_periods()
    {
        var roles = new[]
        {
            Role(Advert(60_000, 70_000, "per annum"), Advert(500, 600, "per day")),
            Role(Advert(60_000, 70_000, "per annum"), Advert(65_000, 75_000, null)),
            Role(Advert(60_000, 70_000, "per annum")),
            Role(Advert(null, null, null)),
        };

        var quality = PayQuality.Measure(roles, LiveSince);

        Assert.Equal(3, quality.RolesWithPay);
        Assert.Equal(1, quality.RolesMixingPeriods);
    }

    [Fact]
    public void Leaves_out_adverts_and_roles_no_longer_live()
    {
        var roles = new[]
        {
            Role(Advert(60_000, 70_000, "per annum"), Advert(500, 600, "per day", lastSeenDaysAgo: 10)),
            Role(Advert(500, 600, "per day", lastSeenDaysAgo: 10)),
        };

        var quality = PayQuality.Measure(roles, LiveSince);

        Assert.Equal(1, quality.AdvertsWithPay);
        Assert.Equal(0, quality.PerDay);
        Assert.Equal(1, quality.RolesWithPay);
    }

    [Fact]
    public void Counts_estimates_from_fewer_similar_adverts_than_the_minimum_sample()
    {
        var quality = PayQuality.Measure([Estimated(4), Estimated(Pay.MinimumSample - 1), Estimated(Pay.MinimumSample)], LiveSince);

        Assert.Equal(3, quality.Estimates);
        Assert.Equal(2, quality.EstimatesBelowMinimum);
    }

    [Fact]
    public void The_minimum_sample_for_a_pay_statistic_is_ten_roles() =>
        Assert.Equal(10, Pay.MinimumSample);
}
