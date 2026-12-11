using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class ScoreBreakdownTests
{
    public static TheoryData<string, JobListing[]> Roles => new()
    {
        { "direct and fresh", [Listing(poster: PosterType.DirectEmployer, firstSeenDaysAgo: 2)] },
        { "agencies, hidden pay", [Listing(company: "Acme Recruitment", min: null, max: null), Listing(company: "Bluefin Recruitment", min: null, max: null)] },
        { "re-posted and old", [Listing(firstSeenDaysAgo: 60), Listing(firstSeenDaysAgo: 30), Listing(firstSeenDaysAgo: 2)] },
        { "scam wording", [Listing(description: "Message me on WhatsApp. A small training fee applies.", min: null, max: null)] },
    };

    [Theory]
    [MemberData(nameof(Roles))]
    public void The_breakdown_adds_up_to_the_score(string _, JobListing[] listings)
    {
        var signal = SignalScorer.Score(Cluster(listings), Now);

        Assert.Equal(SignalScorer.Baseline + signal.Flags.Sum(f => f.Points), signal.Unclamped);
        Assert.Equal(Math.Clamp(signal.Unclamped, 0, 100), signal.Score);
    }

    [Fact]
    public void Each_signal_carries_the_points_it_changed()
    {
        var signal = SignalScorer.Score(Cluster(Listing(poster: PosterType.DirectEmployer, firstSeenDaysAgo: 2)), Now);

        Assert.Equal(10, signal.Flags.Single(f => f.Code == "direct-employer").Points);
        Assert.Equal(5, signal.Flags.Single(f => f.Code == "fresh").Points);
        Assert.Equal(90, signal.Score);
    }

    [Fact]
    public void Scam_signs_and_company_checks_carry_their_penalties()
    {
        var scam = SignalScorer.Score(Cluster(Listing(description: "Message me on WhatsApp to start.")), Now);
        Assert.Equal(-ScamDetector.Penalty(FlagSeverity.High), scam.Flags.Single(f => f.Code == "scam.messaging-app").Points);

        var young = new CompanyRecord { PosterKey = Text.PosterKey("Widget Co Ltd"), Found = true, Name = "WIDGET CO LTD", Status = "active",
            IncorporatedOn = DateOnly.FromDateTime(Now.UtcDateTime).AddDays(-30) };
        var signal = SignalScorer.Score(Cluster(Listing(company: "Widget Co Ltd", poster: PosterType.DirectEmployer)), Now, _ => young);
        Assert.True(signal.Flags.Single(f => f.Code == "company-new").Points < 0);
    }

    [Fact]
    public void A_score_held_at_zero_still_shows_what_the_signals_added_up_to()
    {
        var signal = SignalScorer.Score(Cluster(
            Listing(firstSeenDaysAgo: 90, min: null, max: null, description: "WhatsApp me. Training fee. Paid in bitcoin."),
            Listing(firstSeenDaysAgo: 60, min: null, max: null),
            Listing(firstSeenDaysAgo: 30, min: null, max: null)), Now);

        Assert.Equal(0, signal.Score);
        Assert.True(signal.Unclamped < 0);
    }

    [Theory]
    [InlineData(10, "+10")]
    [InlineData(-15, "−15")]
    [InlineData(0, "0")]
    public void Points_show_their_sign(int points, string text) => Assert.Equal(text, UiFormat.Points(points));
}
