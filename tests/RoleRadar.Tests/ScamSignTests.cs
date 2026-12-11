using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class ScamSignTests
{
    [Theory]
    [InlineData("Please send your bank details so we can set up payroll.", "scam.personal-details")]
    [InlineData("Email us a copy of your passport to apply.", "scam.personal-details")]
    [InlineData("Provide your National Insurance number with your CV.", "scam.personal-details")]
    [InlineData("No interview needed, start Monday!", "scam.no-interview")]
    [InlineData("You'll be hired immediately.", "scam.no-interview")]
    [InlineData("A £50 registration fee applies.", "scam.upfront-fee")]
    public void Spots_jobsaware_warning_signs(string text, string code) =>
        Assert.Contains(ScamDetector.Check(text), f => f.Code == code);

    [Theory]
    [InlineData("We'll ask for your bank details once you accept our offer.")]
    [InlineData("A two-stage interview process with the team.")]
    [InlineData("Our payments team builds bank account integrations.")]
    public void Ordinary_adverts_are_left_alone(string text) => Assert.Empty(ScamDetector.Check(text));

    [Fact]
    public void The_fee_warning_says_agencies_cannot_charge() =>
        Assert.Contains("banned by law", ScamDetector.Check("Training fee required.").Single().Message);

    [Fact]
    public void Pay_at_least_double_the_typical_rate_is_flagged()
    {
        var typical = new SalaryEstimate(45_000, 50_000, 55_000, 20);

        var flag = ScamDetector.UnrealisticPay(Cluster(Listing(min: 110_000, max: 130_000)), typical);

        Assert.Equal("scam.unrealistic-pay", flag?.Code);
        Assert.True(flag!.Points < 0);
    }

    [Fact]
    public void High_but_plausible_pay_small_samples_and_day_rates_are_not_flagged()
    {
        var typical = new SalaryEstimate(45_000, 50_000, 55_000, 20);
        Assert.Null(ScamDetector.UnrealisticPay(Cluster(Listing(min: 80_000, max: 120_000)), typical));
        Assert.Null(ScamDetector.UnrealisticPay(Cluster(Listing(min: 110_000, max: 130_000)), typical with { SampleSize = 5 }));
        Assert.Null(ScamDetector.UnrealisticPay(Cluster(Listing(min: 110_000, max: 130_000)), null));

        var daily = Listing(min: 600, max: 700);
        daily.SalaryType = "per day";
        Assert.Null(ScamDetector.UnrealisticPay(Cluster(daily), typical with { Median = 300 }));
    }

    private static readonly string[] Products =
        ["payments", "insurance", "logistics", "retail", "health", "travel", "energy", "legal", "media", "gaming", "banking", "education"];

    [Fact]
    public void The_analysis_flags_a_role_paying_far_above_its_peers()
    {
        var peers = Enumerable.Range(0, 12).Select(i =>
            Listing(title: ".NET Developer", company: $"Employer {i}", poster: PosterType.DirectEmployer, min: 48_000, max: 52_000, location: $"Town {i}",
            description: $"Team {i} builds {Products[i]} services in C# and Azure."));
        var outlier = Listing(title: ".NET Developer", company: "Too Good Ltd", poster: PosterType.DirectEmployer, min: 150_000, max: 160_000, location: "Leeds",
            description: "Work from home, flexible hours.");
        var snapshot = MarketAnalyzer.Analyze([.. peers, outlier], Now);

        var role = snapshot.Roles.Single(r => r.Cluster.Listings.Contains(outlier));
        Assert.Contains(role.Signal.Flags, f => f.Code == "scam.unrealistic-pay");
        Assert.All(snapshot.Roles.Where(r => r != role), r => Assert.DoesNotContain(r.Signal.Flags, f => f.Code == "scam.unrealistic-pay"));
    }
}
