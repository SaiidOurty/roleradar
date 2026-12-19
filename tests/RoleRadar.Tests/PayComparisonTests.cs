using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// F5 PR 4 (#35): pay comparisons on Insights. Every table has a role count, quartiles and a median, annual pay and day
/// rates are never mixed, and no figure comes from fewer than <see cref="Pay.MinimumSample"/> roles.
/// </summary>
public class PayComparisonTests
{
    private static readonly Dictionary<string, string> RegionOfPlace = new()
    {
        ["Leeds"] = "Yorkshire and The Humber", ["York"] = "Yorkshire and The Humber", ["Manchester"] = "North West", ["London"] = "London",
    };

    private static string? RegionOf(string place) => RegionOfPlace.GetValueOrDefault(place);

    private static RoleView Paid(int pay, string location = "Leeds", string? period = "per annum", string title = "Senior .NET Developer",
        string description = "Building APIs for a retailer.")
    {
        var advert = Listing(title: title, location: location, min: pay, max: pay, description: description);
        advert.SalaryType = period;
        return Role(advert);
    }

    private static RoleView InPlaces(int pay, params string[] places) =>
        Role(Cluster(places.Select(p => { var l = Listing(location: p, min: pay, max: pay); l.SalaryType = "per annum"; return l; }).ToArray()));

    private static IEnumerable<RoleView> Many(int count, Func<int, RoleView> make) => Enumerable.Range(0, count).Select(make);

    [Theory]
    [InlineData(9, null)]
    [InlineData(10, 54_500)]
    public void Pay_by_region_needs_ten_roles(int roles, int? median)
    {
        var region = Assert.Single(Insights.SalaryByRegion(Many(roles, i => Paid(50_000 + i * 1_000)).ToList(), RegionOf));

        Assert.Equal(("Yorkshire and The Humber", roles, (decimal?)median), (region.Label, region.Roles, region.Median));
    }

    [Fact]
    public void Towns_count_with_their_region_and_remote_is_its_own_row()
    {
        var roles = Many(5, i => Paid(50_000 + i * 1_000, "Leeds")).Concat(Many(5, i => Paid(60_000 + i * 1_000, "York")))
            .Concat(Many(10, i => Paid(70_000, "London", description: "Fully remote. Building APIs for a retailer.")))
            .ToList();

        var rows = Insights.SalaryByRegion(roles, RegionOf);

        Assert.Equal([("Remote", 10), ("Yorkshire and The Humber", 10)], rows.Select(r => (r.Label, r.Roles)).Order());
    }

    [Fact]
    public void A_role_in_two_places_counts_only_when_both_are_in_one_region_and_one_in_more_never()
    {
        var roles = new[]
        {
            InPlaces(50_000, "Leeds", "York"),                         // one region: counted
            InPlaces(50_000, "Leeds", "Manchester"),                   // two regions: left out
            InPlaces(50_000, "Leeds", "York", "London"),               // three places: left out (#35)
            InPlaces(50_000, "Atlantis"),                              // not located: left out
        };

        Assert.Equal([("Yorkshire and The Humber", 1)], Insights.SalaryByRegion(roles, RegionOf).Select(r => (r.Label, r.Roles)));
    }

    [Fact]
    public void Day_rates_have_their_own_table_and_never_reach_the_salary_tables()
    {
        var roles = Many(10, i => Paid(500 + i * 10, period: "per day")).Concat(Many(10, i => Paid(50_000 + i * 1_000))).ToList();

        var annual = Assert.Single(Insights.PayByCategory(roles));
        var day = Assert.Single(Insights.DayRatesByCategory(roles));

        Assert.Equal((".NET / C#", 10, 54_500m), (annual.Label, annual.Roles, annual.Median!.Value));
        Assert.Equal((".NET / C#", 10, 545m), (day.Label, day.Roles, day.Median!.Value));   // rounded to £5, not £500
        Assert.Equal(10, Assert.Single(Insights.SalaryBySeniority(roles)).Roles);
        Assert.Equal(10, Assert.Single(Insights.SalaryByRegion(roles, RegionOf)).Roles);
    }

    [Fact]
    public void A_category_shows_day_rates_only_with_ten_roles_and_keeps_its_salary_row_without_figures()
    {
        var roles = Many(9, i => Paid(500 + i * 10, period: "per day")).Concat(Many(3, i => Paid(50_000))).ToList();

        Assert.Empty(Insights.DayRatesByCategory(roles));
        var annual = Assert.Single(Insights.PayByCategory(roles));
        Assert.Equal((3, (decimal?)null), (annual.Roles, annual.Median));
    }

    [Fact]
    public void Seniority_says_how_many_salaried_roles_name_no_level()
    {
        var roles = Many(3, _ => Paid(50_000, title: "Senior .NET Developer")).Concat(Many(1, _ => Paid(50_000, title: ".NET Developer")))
            .Append(Role(Listing(title: "Developer", min: null, max: null)))   // no salary: not counted either way
            .ToList();

        Assert.Equal(0.25, Insights.SalariedWithoutLevelShare(roles));
        Assert.Equal(0, Insights.SalariedWithoutLevelShare([]));
    }
}
