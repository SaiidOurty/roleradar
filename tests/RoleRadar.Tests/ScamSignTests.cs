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

    /// <summary>Round 4, PR 20: the three sentences from a made-up scam that the rules missed.</summary>
    [Theory]
    [InlineData("You will receive payments into your bank account and forward them.", "scam.money-mule")]
    [InlineData("Accept transfers into your personal account, then send them on to our suppliers.", "scam.money-mule")]
    [InlineData("Forward the money you receive into your account within 24 hours.", "scam.money-mule")]
    [InlineData("You will receive payments into your bank account and forward them in Bitcoin.", "scam.crypto")]
    [InlineData("Bitcoin as your salary, paid every Friday.", "scam.crypto")]
    [InlineData("Earn 5000 a week from home, no experience needed.", "scam.too-good")]
    [InlineData("Earn 900 GBP per day from home.", "scam.too-good")]
    [InlineData("Make up to £1,200 a week. No experience required!", "scam.too-good")]
    public void Spots_money_passed_on_crypto_either_way_round_and_pay_without_a_pound_sign(string text, string code) =>
        Assert.Contains(ScamDetector.Check(text), f => f.Code == code);

    [Fact]
    public void The_whole_made_up_scam_gets_three_more_warnings()
    {
        var codes = ScamDetector.Check(
            "You will receive payments into your bank account and forward them in Bitcoin. " +
            "Earn 5000 a week from home, no experience needed.").Select(f => f.Code).ToList();

        Assert.Equal(["scam.money-mule", "scam.crypto", "scam.too-good"], codes);
    }

    /// <summary>How real payments companies, crypto employers and junior roles describe themselves (all made up).</summary>
    [Theory]
    [InlineData("Join our payments team: we help businesses receive payments into their bank accounts and transfer funds across Europe.")]
    [InlineData("We build a crypto payments platform. Experience with Bitcoin and USDT settlement is a plus.")]
    [InlineData("Senior Engineer at a cryptocurrency exchange, salary £90,000 plus bonus.")]
    [InlineData("Our open banking API lets customers send money from their account to merchants instantly.")]
    [InlineData("Helpdesk analyst: handle around 100 calls a day. No experience needed, full training given.")]
    [InlineData("Contract Java developer, £550 per day outside IR35, five years' experience required.")]
    public void Fintech_crypto_employers_and_ordinary_pay_are_left_alone(string text) => Assert.Empty(ScamDetector.Check(text));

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
