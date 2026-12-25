using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #168 (Feature 7, part b): the verdict bands mean something. No concern is "Likely real", one real concern is "Mixed
/// signals", two or more is "Treat with caution". An agency advert with nothing else wrong is no longer "Mixed signals".
/// </summary>
public class VerdictBandTests
{
    private static RoleSignal Score(params JobListing[] listings) => SignalScorer.Score(Cluster(listings), Now);

    // Seen 20 days ago: neither "fresh" (+5) nor "long-running" (-20), so only the signals under test count.
    private static JobListing Agency(decimal? pay = 60_000) => Listing(min: pay, max: pay, firstSeenDaysAgo: 20);

    [Fact]
    public void A_clean_agency_advert_is_likely_real()
    {
        var signal = Score(Agency());

        Assert.Equal(SignalScorer.Baseline - SignalScorer.AgencyOnlyPenalty, signal.Score);
        Assert.Equal(Verdict.LikelyReal, signal.Verdict);
    }

    [Fact]
    public void One_concern_is_mixed_signals()
    {
        var hiddenPay = Score(Agency(pay: null));

        Assert.Equal(60, hiddenPay.Score);
        Assert.Equal(Verdict.MixedSignals, hiddenPay.Verdict);
    }

    [Fact]
    public void Two_concerns_are_treat_with_caution()
    {
        // Hidden pay (-10) and re-posted once (-15) on top of agency only (-5).
        var first = Listing(min: null, max: null, firstSeenDaysAgo: 20);
        var again = Listing(min: null, max: null, firstSeenDaysAgo: 10);

        var signal = Score(first, again);

        Assert.Equal(45, signal.Score);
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
