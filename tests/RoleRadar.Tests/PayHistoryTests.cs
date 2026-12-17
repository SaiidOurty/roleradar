using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// F5 PR 6 (#35): each day's history keeps annual pay and day rates apart, each with its role count and quartiles under
/// the PR 1–2 rules (stated period, plausibility, <see cref="Pay.MinimumSample"/>). Storage only: nothing shows it yet.
/// </summary>
public class PayHistoryTests
{
    private static RoleView Paid(int pay, string period)
    {
        var advert = Listing(min: pay, max: pay);
        advert.SalaryType = period;
        return Role(advert);
    }

    private static IEnumerable<RoleView> Many(int count, int from, int step, string period) =>
        Enumerable.Range(0, count).Select(i => Paid(from + i * step, period));

    [Fact]
    public void Annual_pay_and_day_rates_are_summarised_apart()
    {
        var roles = Many(10, 50_000, 1_000, "per annum").Concat(Many(10, 500, 10, "per day")).ToList();

        Assert.Equal(new PaySummary(10, 52_000, 54_500, 57_000), Insights.AnnualPay(roles));
        Assert.Equal(new PaySummary(10, 520, 545, 570), Insights.DayRates(roles));   // to the nearest £5, not £500
    }

    [Fact]
    public void Below_ten_roles_the_count_is_kept_without_figures()
    {
        var roles = Many(9, 50_000, 1_000, "per annum").Concat(Many(3, 500, 10, "per day")).ToList();

        Assert.Equal(new PaySummary(9, null, null, null), Insights.AnnualPay(roles));
        Assert.Equal(new PaySummary(3, null, null, null), Insights.DayRates(roles));
    }

    [Fact]
    public void Hourly_and_implausible_pay_are_in_neither()
    {
        var roles = new[] { Paid(40, "per hour"), Paid(3_000, "per annum"), Paid(4_000, "per day") };

        Assert.Equal(0, Insights.AnnualPay(roles).Roles);
        Assert.Equal(0, Insights.DayRates(roles).Roles);
    }

    [Fact]
    public void The_annual_median_is_the_one_history_already_stored()
    {
        var roles = Many(10, 50_000, 1_000, "per annum").ToList();

        Assert.Equal(Insights.MedianSalary(roles), Insights.AnnualPay(roles).Median);
    }
}
