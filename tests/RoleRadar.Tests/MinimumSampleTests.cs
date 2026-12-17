using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// F5 PR 2 (#35): every pay statistic needs <see cref="Pay.MinimumSample"/> roles, counts each role once, never mixes
/// day rates with salaries, and leaves out figures implausible for their period.
/// </summary>
public class MinimumSampleTests
{
    private static RoleView Paid(int pay, string title = "Senior .NET Developer", string location = "Leeds",
        string company = "Acme Recruitment", string? period = "per annum", string description = "Building APIs for a retailer.")
    {
        var advert = Listing(title: title, company: company, location: location, min: pay, max: pay, description: description);
        advert.SalaryType = period;
        return Role(advert);
    }

    private static List<RoleView> Salaried(int count, Func<int, RoleView>? make = null) =>
        Enumerable.Range(0, count).Select(i => make is null ? Paid(50_000 + i * 1_000) : make(i)).ToList();

    [Theory]
    [InlineData(9, null)]
    [InlineData(10, 54_500)]
    public void Pay_by_seniority_needs_ten_roles(int roles, int? median)
    {
        var senior = Assert.Single(Insights.SalaryBySeniority(Salaried(roles)));

        Assert.Equal(("Senior", roles, (decimal?)median), (senior.Label, senior.Roles, senior.Median));
    }

    [Theory]
    [InlineData(9, null)]
    [InlineData(10, 54_500)]
    public void Pay_by_working_pattern_needs_ten_roles(int roles, int? median)
    {
        var remote = Assert.Single(Insights.SalaryByWorkMode(Salaried(roles, i => Paid(50_000 + i * 1_000, description: "Fully remote. Building APIs for a retailer."))));

        Assert.Equal(("Remote", roles, (decimal?)median), (remote.Label, remote.Roles, remote.Median));
    }

    [Theory]
    [InlineData(9, false)]
    [InlineData(10, true)]
    public void Pay_by_place_lists_only_places_with_ten_roles(int roles, bool listed) =>
        Assert.Equal(listed, Insights.SalaryByPlace(Salaried(roles)).Any(b => b.Label == "Leeds" && b.Median == 54_500));

    [Theory]
    [InlineData(9, null)]
    [InlineData(10, 54_500)]
    public void Pay_by_month_needs_ten_roles(int roles, int? median)
    {
        var month = Assert.Single(Insights.SalaryByMonth(Salaried(roles)));

        Assert.Equal((roles, (decimal?)median), (month.Roles, month.Median));
    }

    [Theory]
    [InlineData(9, null)]
    [InlineData(10, 54_500)]
    public void A_category_median_and_the_daily_median_need_ten_roles(int roles, int? median)
    {
        var all = Salaried(roles).Append(Role(Listing(min: null, max: null))).ToList();
        var category = Assert.Single(Insights.ByCategory(all));

        Assert.Equal((roles + 1, roles, (decimal?)median), (category.Roles, category.SalariedRoles, category.MedianSalary));
        Assert.Equal(median, (int?)Insights.MedianSalary(all));
    }

    [Theory]
    [InlineData(9, false)]
    [InlineData(10, true)]
    public void An_estimate_needs_ten_similar_roles(int roles, bool estimated)
    {
        var pool = Salaried(roles, i => Paid(50_000 + i * 1_000, company: $"Agency {i}")).Select(r => r.Cluster);

        var estimate = SalaryEstimator.Estimate("Senior .NET Developer", pool);

        Assert.Equal(estimated, estimate is not null);
        if (estimate is not null) Assert.Equal(roles, estimate.SampleSize);
    }

    [Fact]
    public void Six_agencies_posting_one_role_are_one_data_point()
    {
        var shared = Cluster(Enumerable.Range(0, 6)
            .Select(i => Listing(title: "Senior .NET Developer", company: $"Agency {i}", min: 60_000, max: 60_000)).ToArray());
        var others = Salaried(8, i => Paid(50_000 + i * 1_000, company: $"Other {i}")).Select(r => r.Cluster);

        Assert.Null(SalaryEstimator.Estimate("Senior .NET Developer", others.Append(shared)));   // 9 roles, not 14 adverts
        Assert.Equal(10, SalaryEstimator.Estimate("Senior .NET Developer", others.Append(shared).Append(Paid(70_000, company: "Late").Cluster))!.SampleSize);
    }

    [Fact]
    public void Day_rates_and_salaries_never_share_a_statistic()
    {
        var roles = Salaried(9).Concat(Salaried(10, i => Paid(500 + i * 10, period: "per day"))).ToList();

        var senior = Assert.Single(Insights.SalaryBySeniority(roles));
        Assert.Equal((9, (decimal?)null), (senior.Roles, senior.Median));
        Assert.Null(Insights.MedianSalary(roles));
        Assert.Null(SalaryEstimator.Estimate("Senior .NET Developer", roles.Select(r => r.Cluster)));
    }

    [Theory]
    [InlineData(4_999, "per annum", false)]
    [InlineData(5_000, "per annum", true)]
    [InlineData(3_000, "per day", true)]
    [InlineData(3_001, "per day", false)]
    [InlineData(500, "per hour", true)]
    [InlineData(501, "per hour", false)]
    [InlineData(2_500, null, false)]     // inferred annual, but under £5,000
    public void A_figure_is_plausible_only_within_its_periods_bounds(int pay, string? period, bool plausible)
    {
        var advert = Listing(min: pay, max: pay);
        advert.SalaryType = period;

        Assert.Equal(plausible, Pay.Of(advert)!.Value.Plausible);
    }

    [Fact]
    public void An_implausible_salary_is_shown_but_left_out_of_statistics()
    {
        var role = Paid(3_000);

        Assert.Equal((3_000m, 3_000m), role.Cluster.DisclosedSalary);
        Assert.False(role.Cluster.Pay!.Plausible);
        Assert.Null(Insights.RoleMidpoint(role));
    }

    [Fact]
    public void One_implausible_advert_is_left_out_of_its_roles_range()
    {
        var typo = Listing(company: "Bluefin Recruitment", min: 60, max: 60);
        typo.SalaryType = "per annum";
        var role = Role(Cluster(Paid(60_000).Cluster.Listings[0], Paid(70_000, company: "Core Resourcing").Cluster.Listings[0], typo));

        Assert.Equal((60_000m, 70_000m), role.Cluster.DisclosedSalary);
        Assert.Equal(65_000m, Insights.RoleMidpoint(role));
    }

    [Fact]
    public void Implausible_adverts_are_counted_for_the_log()
    {
        var quality = PayQuality.Measure([Paid(3_000), Paid(4_000, period: "per day"), Paid(60_000)], Now.AddDays(-3));

        Assert.Equal(2, quality.Implausible);
    }
}
