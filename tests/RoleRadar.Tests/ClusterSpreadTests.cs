using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// One advertiser's adverts must not snowball into a role spread across the country (#77): an advert with no
/// usable place can't link towns together, and copies of one template at clearly different pay are different openings.
/// </summary>
public class ClusterSpreadTests
{
    private const string Template =
        "Noir are looking for a .NET Developer to join a growing software house. You will build C# and ASP.NET Core " +
        "services, work with SQL Server and Azure, and help shape the team's engineering practices.";

    private static JobListing Copy(decimal? min, decimal? max, string location = "London", string? period = null,
        JobSource source = JobSource.Reed, string? description = null)
    {
        var advert = Listing(".NET Developer", "Noir", PosterType.Agency, location, min, max, description ?? Template, source: source);
        advert.SalaryType = period;
        return advert;
    }

    private static bool Together(IReadOnlyList<RoleCluster> roles, JobListing a, JobListing b) =>
        roles.Single(r => r.Listings.Contains(a)).Listings.Contains(b);

    [Fact]
    public void An_advert_on_another_board_with_no_usable_place_does_not_link_towns()
    {
        var leeds = Copy(45_000, 65_000, "Leeds", description: "Leeds fintech: payments APIs in C# with event sourcing on Azure.");
        var bristol = Copy(45_000, 65_000, "Bristol", description: "Bristol insurer: claims platform on .NET 8, SQL Server and Angular.");
        var nowhere = Copy(45_000, 65_000, "UK", source: JobSource.Adzuna, description: "A .NET role with a client in the UK.");

        var roles = DuplicateClusterer.Cluster([leeds, bristol, nowhere]);

        Assert.False(Together(roles, leeds, bristol));
        Assert.False(Together(roles, leeds, nowhere));
    }

    [Fact]
    public void The_same_advert_on_two_boards_in_the_same_town_is_still_one_role()
    {
        var reed = Copy(45_000, 65_000, "Leeds", description: "Leeds fintech: payments APIs in C# with event sourcing on Azure.");
        var adzuna = Copy(45_000, 65_000, "Leeds, West Yorkshire", source: JobSource.Adzuna, description: "Payments APIs in Leeds.");

        Assert.Single(DuplicateClusterer.Cluster([reed, adzuna]));
    }

    [Fact]
    public void Copies_of_one_template_at_clearly_different_pay_are_different_roles()
    {
        var copies = new[] { Copy(35_000, 65_000), Copy(60_000, 80_000), Copy(80_000, 100_000) };

        var roles = DuplicateClusterer.Cluster(copies);

        Assert.Equal(3, roles.Count);
    }

    [Theory]
    [InlineData(60_000, 70_000, true)]    // midpoints £65k and £55k: London 18% higher, inside the band
    [InlineData(75_000, 85_000, false)]   // midpoints £80k and £55k: London 45% higher, a different opening
    public void London_and_regional_pay_for_one_job_split_only_beyond_the_band(int londonMin, int londonMax, bool together)
    {
        var london = Copy(londonMin, londonMax, "London");
        var leeds = Copy(50_000, 60_000, "Leeds");

        Assert.Equal(together, Together(DuplicateClusterer.Cluster([london, leeds]), london, leeds));
    }

    [Fact]
    public void The_band_is_measured_from_the_lowest_midpoint_across_the_whole_role()
    {
        // Each step is within 25% of the one before, but the top is 44% above the bottom: no chain of copies.
        var copies = new[] { Copy(50_000, 50_000), Copy(60_000, 60_000), Copy(72_000, 72_000) };

        var roles = DuplicateClusterer.Cluster(copies);

        Assert.False(Together(roles, copies[0], copies[2]));
        Assert.True(Together(roles, copies[0], copies[1]));
    }

    [Fact]
    public void Annual_salaries_and_day_rates_are_never_one_role()
    {
        var annual = Copy(60_000, 70_000, period: "per annum");
        var daily = Copy(500, 550, period: "per day");

        Assert.Equal(2, DuplicateClusterer.Cluster([annual, daily]).Count);
    }

    [Fact]
    public void An_advert_without_pay_cannot_bridge_two_pay_bands()
    {
        var low = Copy(45_000, 55_000);
        var unpaid = Copy(null, null);
        var high = Copy(85_000, 95_000);

        var roles = DuplicateClusterer.Cluster([low, unpaid, high]);

        Assert.False(Together(roles, low, high));
    }

    [Fact]
    public void Two_advertisers_cannot_bridge_one_advertisers_pay_bands()
    {
        var low = Copy(45_000, 55_000);
        var high = Copy(85_000, 95_000);
        var other = Listing(".NET Developer", "Bright Talent", PosterType.Agency, "London", null, null, Template);

        var roles = DuplicateClusterer.Cluster([low, other, high]);

        Assert.False(Together(roles, low, high));
    }

    [Fact]
    public void Copies_without_pay_from_one_advertiser_stay_one_role()
    {
        Assert.Single(DuplicateClusterer.Cluster([Copy(null, null), Copy(null, null, "Leeds")]));
    }

    [Fact]
    public void The_result_does_not_depend_on_the_order_adverts_arrive_in()
    {
        var copies = new[] { Copy(50_000, 50_000), Copy(null, null), Copy(60_000, 60_000), Copy(72_000, 72_000) };

        static string Shape(IEnumerable<RoleCluster> roles) =>
            string.Join("|", roles.Select(r => string.Join(",", r.Listings.Select(l => l.ExternalId).Order())).Order());

        Assert.Equal(Shape(DuplicateClusterer.Cluster(copies)), Shape(DuplicateClusterer.Cluster(copies.Reverse().ToArray())));
    }
}
