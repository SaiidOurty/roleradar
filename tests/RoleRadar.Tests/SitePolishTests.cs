using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Small wording and display fixes on cards and pages (#64).</summary>
public class SitePolishTests
{
    private static JobListing Paid(decimal min, decimal max, string? period, string location = "London")
    {
        var listing = Listing(min: min, max: max, location: location);
        listing.SalaryType = period;
        return listing;
    }

    [Theory]
    [InlineData("per day", 400, 450, "£400–£450/day")]
    [InlineData("per hour", 30, 35, "£30–£35/hour")]
    [InlineData("per annum", 35_000, 35_000, "£35k/year")]
    [InlineData(null, 400, 450, "£400–£450/day (inferred)")]            // the board didn't say: read by size, and said so (F5 PR 3)
    [InlineData("per week", 900, 1_000, "£900–£1k/day (inferred)")]     // a period we don't use: the same
    public void Pay_names_its_period_and_says_when_it_is_inferred(string? period, int min, int max, string shown) =>
        Assert.Equal(shown, UiFormat.SalaryWithBasis(Role(Paid(min, max, period))));

    [Fact]
    public void A_role_whose_adverts_dont_all_say_has_no_period_and_a_mixed_role_shows_its_main_one()
    {
        Assert.Equal(PayPeriod.Day, Cluster(Paid(400, 450, "per day"), Paid(420, 500, "Per Day")).SalaryPeriod);
        var mixed = Cluster(Paid(400, 450, "per day"), Paid(50_000, 60_000, "per annum"));   // a tie: the salary wins (#35)
        Assert.Equal((PayPeriod.Year, (50_000m, 60_000m)), (mixed.SalaryPeriod, mixed.DisclosedSalary));
        Assert.Null(Cluster(Paid(400, 450, "per day"), Paid(420, 500, null)).SalaryPeriod);
        Assert.Equal(PayPeriod.Day, Cluster(Paid(400, 450, "per day"), Listing(min: null, max: null)).SalaryPeriod);   // no pay, no say
        Assert.Equal("~£43k–£61k (estimated)", UiFormat.SalaryWithBasis(Role(Listing(min: null, max: null)) with { EstimatedSalary = new SalaryEstimate(43_000, 50_000, 61_000, 5) }));
    }

    [Fact]
    public void Remote_is_said_once_on_a_card()
    {
        var remote = Role(Listing(location: "Remote", description: "Fully remote. " + CloudPlatformAd));
        var remoteFromLeeds = Role(Listing(location: "Leeds", description: "Fully remote. " + CloudPlatformAd));
        var remoteContract = Role(Listing(location: "Remote", min: 400, max: 450, description: "Fully remote contract, outside IR35. " + CloudPlatformAd));

        Assert.Equal("", UiFormat.WorkLine(remote.Cluster.Arrangement, UiFormat.PlaceLine(remote, measured: false, null)));
        // #164: a remote role's place line says "Remote (UK)" even when it was advertised under a city, so not again here.
        Assert.Equal("", UiFormat.WorkLine(remoteFromLeeds.Cluster.Arrangement, UiFormat.PlaceLine(remoteFromLeeds, measured: false, null)));
        Assert.Equal("", UiFormat.WorkLine(remoteFromLeeds.Cluster.Arrangement, UiFormat.PlaceLine(remoteFromLeeds, measured: true, null)));
        Assert.Equal("Contract, outside IR35", UiFormat.WorkLine(remoteContract.Cluster.Arrangement, UiFormat.PlaceLine(remoteContract, measured: true, null)));
    }

    [Fact]
    public void Only_a_measured_distance_is_called_a_straight_line()
    {
        var office = Role(Listing(location: "Cambridge"), Listing(location: "Ely"));
        var remote = Role(Listing(location: "Leeds", description: "Fully remote. " + CloudPlatformAd));

        Assert.Equal("Straight-line distance to the role's nearest place (Cambridge, Ely), not a commute",
            UiFormat.PlaceTitle(office, measured: true, new RoleDistance("Ely", 3)));
        Assert.Equal("Cambridge, Ely", UiFormat.PlaceTitle(office, measured: true, null));    // location not precise
        Assert.Equal("Remote within the UK. Advertised under Leeds", UiFormat.PlaceTitle(remote, measured: true, null));   // #164
        Assert.Equal("Cambridge, Ely", UiFormat.PlaceTitle(office, measured: false, null));
    }

    [Theory]
    [InlineData(1, "Show 1 more role")]
    [InlineData(47, "Show the other 47 roles")]
    [InlineData(50, "Show the other 50 roles")]
    [InlineData(51, "Show 50 more of 51 roles")]
    public void The_show_more_button_reads_naturally(int remaining, string text) =>
        Assert.Equal(text, UiFormat.ShowMore(remaining, pageSize: 50));

    [Theory]
    [InlineData("Pages", "About.razor")]
    [InlineData("Layout", "MainLayout.razor")]   // the footer on every page (#74)
    public void The_site_names_only_the_job_board_used(string folder, string file) =>
        Assert.DoesNotContain("Adzuna", File.ReadAllText(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "Components", folder, file)));
}
