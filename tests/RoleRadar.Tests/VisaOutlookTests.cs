using RoleRadar.Core;
using RoleRadar.Web.Api.Contracts;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class VisaOutlookTests
{
    [Theory]
    [InlineData("Unfortunately we are unable to offer visa sponsorship for this role.")]
    [InlineData("We cannot sponsor visas.")]
    [InlineData("We can't consider applicants who require sponsorship.")]
    [InlineData("No sponsorship available.")]
    [InlineData("You must be able to work in the UK without sponsorship.")]
    [InlineData("Sponsorship is not available for this position.")]
    [InlineData("Candidates must already have the right to work in the UK.")]
    [InlineData("You must hold full right to work in the UK.")]
    [InlineData("We do not offer sponsorship.")]
    public void Reads_a_refusal(string text) => Assert.Equal(SponsorshipWording.Refused, VisaChecks.Read(text));

    [Theory]
    [InlineData("Visa sponsorship available for the right candidate.")]
    [InlineData("We can offer sponsorship.")]
    [InlineData("Sponsorship is available.")]
    [InlineData("We sponsor Skilled Worker visas.")]
    [InlineData("We are happy to provide visa sponsorship.")]
    public void Reads_an_offer(string text) => Assert.Equal(SponsorshipWording.Offered, VisaChecks.Read(text));

    [Theory]
    [InlineData("A great .NET role in Leeds with hybrid working.")]
    [InlineData("You will sponsor the platform roadmap as a senior engineer.")]
    [InlineData("You will have the right to work on greenfield projects.")]
    [InlineData("")]
    public void Says_nothing_when_sponsorship_isnt_mentioned(string text) =>
        Assert.Equal(SponsorshipWording.NotMentioned, VisaChecks.Read(text));

    [Fact]
    public void A_refusal_anywhere_in_the_role_wins_over_an_offer()
    {
        var role = Cluster(
            Listing(description: "Visa sponsorship available."),
            Listing(company: "Bluefin Recruitment", description: "Sponsorship is not available for this role."));

        Assert.Equal(SponsorshipWording.Refused, VisaChecks.Wording(role));
    }

    [Fact]
    public void Wording_found_only_in_the_full_text_counts()
    {
        var listing = Listing(description: "A great .NET role.");
        Assert.Equal(SponsorshipWording.NotMentioned, VisaChecks.Wording(listing));

        AdvertText.Apply(listing, new AdvertDetails(null, null, null, null, "We are unable to offer sponsorship."), Now);

        Assert.Contains(VisaChecks.RefusedCode, AdvertText.Codes(listing.TextSignals));
        Assert.Equal(SponsorshipWording.Refused, VisaChecks.Wording(listing));
    }

    [Theory]
    [InlineData(45_000, 55_000, VisaPay.Meets)]
    [InlineData(35_000, 45_000, VisaPay.Partly)]
    [InlineData(30_000, 35_000, VisaPay.NewEntrantOnly)]
    [InlineData(25_000, 30_000, VisaPay.Below)]
    [InlineData(500, 600, VisaPay.Unknown)]
    public void Compares_the_stated_annual_salary_with_the_thresholds(int min, int max, VisaPay expected) =>
        Assert.Equal(expected, VisaChecks.PayAgainstThreshold(Cluster(Listing(min: min, max: max))));

    [Fact]
    public void A_day_rate_or_no_salary_cant_be_compared()
    {
        var daily = Listing(min: 450, max: 550);
        daily.SalaryType = "per day";
        Assert.Equal(VisaPay.Unknown, VisaChecks.PayAgainstThreshold(Cluster(daily)));
        Assert.Equal(VisaPay.Unknown, VisaChecks.PayAgainstThreshold(Cluster(Listing(min: null, max: null))));
    }

    [Fact]
    public void A_licensed_employer_that_refuses_is_left_out_of_the_sponsor_filter()
    {
        string[] register = ["Organisation Name,Town/City,County,Type & Rating,Route", "F-Secure (UK) Limited,Gerrards Cross,,Worker (A rating),Skilled Worker"];
        var listings = new List<JobListing>
        {
            Listing(title: ".NET Developer", company: "F-Secure", poster: PosterType.DirectEmployer,
                description: "Applicants must already have the right to work in the UK."),
        };
        var role = Assert.Single(MarketAnalyzer.Analyze(listings, Now, sponsors: VisaSponsors.Index(register)).Roles);

        Assert.True(role.Visa!.Licensed);
        Assert.True(role.Visa.LicensedButRefuses);
        Assert.False(role.VisaSponsor);
        Assert.Empty(new RoleQuery(VisaSponsor: true).Apply([role]));
        Assert.Equal("Refused", RoleSummary.From(role).SponsorshipWording);
    }

    [Fact]
    public void Without_the_register_there_is_no_visa_picture() =>
        Assert.Null(Assert.Single(MarketAnalyzer.Analyze([Listing()], Now).Roles).Visa);
}
