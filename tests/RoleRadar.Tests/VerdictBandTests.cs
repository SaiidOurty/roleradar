using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #168 (Feature 7, part b) made the verdict bands mean something; fix prompt round 2 (PR 6) re-balanced them towards
/// 40% Likely real, 45% Mixed, 15% Caution. No concern is "Likely real"; an unnamed employer or hidden pay is "Mixed
/// signals"; a re-post or a long run on top of an unnamed employer is "Treat with caution".
/// </summary>
public class VerdictBandTests
{
    private static RoleSignal Score(params JobListing[] listings) => SignalScorer.Score(Cluster(listings), Now);

    // Seen 20 days ago: neither "fresh" (+5) nor "long-running" (-20), so only the signals under test count.
    private static JobListing Agency(decimal? pay = 60_000) => Listing(min: pay, max: pay, firstSeenDaysAgo: 20);

    [Fact]
    public void A_clean_direct_advert_is_likely_real()
    {
        var signal = Score(Listing(poster: PosterType.DirectEmployer, min: 60_000, max: 60_000, firstSeenDaysAgo: 20));

        Assert.Equal(85, signal.Score);
        Assert.Equal(Verdict.LikelyReal, signal.Verdict);
    }

    [Fact]
    public void A_clean_agency_advert_is_mixed_signals_because_the_employer_isnt_named()
    {
        var signal = Score(Agency());

        Assert.Equal(SignalScorer.Baseline - SignalScorer.AgencyOnlyPenalty, signal.Score);
        Assert.Equal(Verdict.MixedSignals, signal.Verdict);
    }

    [Fact]
    public void A_new_agency_advert_is_likely_real()
    {
        // New this week (+5) speaks for it.
        var signal = Score(Listing(min: 60_000, max: 60_000, firstSeenDaysAgo: 2));

        Assert.Equal(70, signal.Score);
        Assert.Equal(Verdict.LikelyReal, signal.Verdict);
    }

    [Fact]
    public void An_unnamed_employer_and_hidden_pay_are_mixed_signals()
    {
        var hiddenPay = Score(Agency(pay: null));

        Assert.Equal(55, hiddenPay.Score);
        Assert.Equal(Verdict.MixedSignals, hiddenPay.Verdict);
    }

    [Fact]
    public void A_repost_on_top_of_an_unnamed_employer_is_treat_with_caution()
    {
        // Re-posted once (-15) on top of agency only (-10).
        var first = Listing(min: 60_000, max: 60_000, firstSeenDaysAgo: 20);
        var again = Listing(min: 60_000, max: 60_000, firstSeenDaysAgo: 10);

        var signal = Score(first, again);

        Assert.Equal(50, signal.Score);
        Assert.Equal(Verdict.TreatWithCaution, signal.Verdict);
    }

    [Theory]
    [InlineData(100, Verdict.LikelyReal)]
    [InlineData(SignalScorer.LikelyRealFrom, Verdict.LikelyReal)]
    [InlineData(SignalScorer.LikelyRealFrom - 1, Verdict.MixedSignals)]
    [InlineData(SignalScorer.MixedSignalsFrom, Verdict.MixedSignals)]
    [InlineData(SignalScorer.MixedSignalsFrom - 1, Verdict.TreatWithCaution)]
    [InlineData(0, Verdict.TreatWithCaution)]
    public void The_bands_start_where_the_constants_say(int score, Verdict expected) =>
        Assert.Equal(expected, SignalScorer.VerdictFor(score));
}
