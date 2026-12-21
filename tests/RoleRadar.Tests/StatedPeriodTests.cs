using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// F5 PR 1 (#35): what a pay figure is per comes from the board's stated period; the size of the figure is only the
/// fallback, and then the period is marked inferred.
/// </summary>
public class StatedPeriodTests
{
    private static JobListing Advert(decimal? min, decimal? max, string? period, string company = "Acme Recruitment")
    {
        var advert = Listing(company: company, min: min, max: max);
        advert.SalaryType = period;
        return advert;
    }

    [Theory]
    [InlineData(1_800, "per annum", PayPeriod.Year, true)]
    [InlineData(2_500, "per day", PayPeriod.Day, true)]
    [InlineData(40, "per hour", PayPeriod.Hour, true)]
    [InlineData(60_000, null, PayPeriod.Year, false)]
    [InlineData(2_001, null, PayPeriod.Year, false)]
    [InlineData(2_000, null, PayPeriod.Day, false)]
    [InlineData(151, null, PayPeriod.Day, false)]
    [InlineData(150, null, PayPeriod.Hour, false)]
    [InlineData(500, "per week", PayPeriod.Day, false)]   // a period the site doesn't use: inferred by size
    public void The_period_is_the_stated_one_else_inferred_from_the_figure(int pay, string? period, PayPeriod expected, bool stated)
    {
        var advertPay = Pay.Of(Advert(pay, pay, period));

        Assert.Equal(new StatedPay(pay, pay, expected, stated), advertPay);
    }

    [Fact]
    public void An_advert_without_stated_pay_has_none() => Assert.Null(Pay.Of(Advert(null, null, "per annum")));

    [Theory]
    [InlineData(1_800, "per annum", true)]
    [InlineData(2_500, "per day", false)]
    [InlineData(2_500, "per hour", false)]
    [InlineData(60_000, null, true)]
    [InlineData(1_800, null, false)]
    public void Only_annual_pay_is_an_annual_salary(int pay, string? period, bool annual) =>
        Assert.Equal(annual, Advert(pay, pay, period).AnnualSalaryRange is not null);

    [Theory]
    [InlineData(60_000, "per annum", 60_000)]
    [InlineData(1_800, "per annum", null)]   // annual as stated, but implausible: left out of statistics (PR 2)
    [InlineData(2_500, "per day", null)]
    [InlineData(40, "per hour", null)]
    [InlineData(100, null, null)]
    public void A_roles_annual_midpoint_follows_the_stated_period(int pay, string? period, int? midpoint) =>
        Assert.Equal(midpoint, (int?)Insights.RoleMidpoint(Role(Advert(pay, pay, period))));

    [Fact]
    public void The_estimator_uses_annual_pay_only()
    {
        var pool = SalaryEstimator.Prepare([Cluster(Advert(60_000, 60_000, "per annum")), Cluster(Advert(2_500, 2_500, "per day")), Cluster(Advert(40, 40, "per hour"))]);

        Assert.Equal([60_000m], pool.Select(p => p.Midpoint));
    }

    [Fact]
    public void A_role_mixing_day_rates_and_salaries_shows_its_main_period_and_says_it_mixes()
    {
        var role = Cluster(Advert(60_000, 70_000, "per annum"), Advert(500, 600, "per day", "Bluefin Recruitment"));

        Assert.Equal((60_000m, 70_000m), role.DisclosedSalary);
        Assert.Equal(PayPeriod.Year, role.SalaryPeriod);
        Assert.True(role.Pay!.MixedPeriods);
        Assert.Equal(1, PayQuality.Measure([Role(role)], Now.AddDays(-3)).RolesMixingPeriods);
    }

    [Fact]
    public void The_main_period_is_the_one_most_adverts_use()
    {
        var role = Cluster(Advert(500, 550, "per day"), Advert(520, 600, "per day", "Bluefin Recruitment"), Advert(60_000, 60_000, "per annum", "Core Resourcing"));

        Assert.Equal((500m, 600m), role.DisclosedSalary);
        Assert.Equal(PayPeriod.Day, role.SalaryPeriod);
        Assert.Null(Insights.RoleMidpoint(Role(role)));
    }

    [Fact]
    public void Without_a_stated_period_a_role_keeps_its_pay_and_its_period_is_inferred()
    {
        var role = Cluster(Advert(60_000, 70_000, null));

        Assert.Equal((60_000m, 70_000m), role.DisclosedSalary);
        Assert.Null(role.SalaryPeriod);   // not stated: pages show "/year (inferred)" (F5 PR 3)
        Assert.Equal(new RolePay(60_000, 70_000, PayPeriod.Year, PeriodStated: false, MixedPeriods: false), role.Pay);
    }

    [Fact]
    public void A_period_counts_as_stated_for_a_role_only_when_every_advert_in_it_states_it()
    {
        var role = Cluster(Advert(60_000, 70_000, "per annum"), Advert(62_000, 72_000, null, "Bluefin Recruitment"));

        Assert.False(role.Pay!.PeriodStated);
        Assert.Null(role.SalaryPeriod);
        Assert.False(role.Pay.MixedPeriods);
    }

    [Theory]
    [InlineData(500, "per day", true)]
    [InlineData(30, "per hour", false)]   // #114: PAYE and temporary roles pay by the hour too
    [InlineData(1_800, "per annum", false)]
    [InlineData(500, null, true)]
    [InlineData(60_000, null, false)]
    public void A_day_rate_marks_an_advert_as_a_contract_but_hourly_pay_alone_does_not(int pay, string? period, bool contract)
    {
        var advert = Advert(pay, pay, period);
        advert.Description = "Join our engineering team building APIs.";

        Assert.Equal(contract, WorkArrangements.ForRole(Cluster(advert)).Contract);
    }
}
