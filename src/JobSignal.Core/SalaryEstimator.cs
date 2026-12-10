namespace JobSignal.Core;

/// <summary>
/// Estimates the likely salary of a "competitive salary" advert from similar
/// adverts that do disclose pay. Day rates (contract roles) are excluded.
/// </summary>
public static class SalaryEstimator
{
    public const int MinimumSample = 3;
    private const decimal DayRateCeiling = 2_000m;

    public static SalaryEstimate? Estimate(
        string title, IEnumerable<JobListing> pool, double minTitleSimilarity = 0.5)
    {
        var targetTokens = Text.TitleTokens(title);
        var targetSeniority = SeniorityClassifier.FromTitle(title);

        var midpoints = pool
            .Where(l => l.HasDisclosedSalary)
            .Select(l => (Listing: l, Mid: Midpoint(l)))
            .Where(x => x.Mid > DayRateCeiling)
            .Where(x => SeniorityClassifier.FromTitle(x.Listing.Title) is var s &&
                        (s == targetSeniority || s == Seniority.Unknown || targetSeniority == Seniority.Unknown))
            .Where(x => Text.Jaccard(targetTokens, Text.TitleTokens(x.Listing.Title)) >= minTitleSimilarity)
            // One data point per advertiser + title so one agency posting 10 copies can't skew it.
            .DistinctBy(x => (Text.PosterKey(x.Listing.Company), x.Listing.Title.ToLowerInvariant()))
            .Select(x => x.Mid)
            .Order()
            .ToList();

        if (midpoints.Count < MinimumSample) return null;

        return new SalaryEstimate(
            RoundToHundred(Percentile(midpoints, 0.25)),
            RoundToHundred(Percentile(midpoints, 0.5)),
            RoundToHundred(Percentile(midpoints, 0.75)),
            midpoints.Count);
    }

    private static decimal Midpoint(JobListing l)
    {
        var min = l.SalaryMin ?? l.SalaryMax ?? 0;
        var max = l.SalaryMax ?? l.SalaryMin ?? 0;
        return (min + max) / 2;
    }

    /// <summary>Linear-interpolated percentile of an already-sorted list.</summary>
    internal static decimal Percentile(IReadOnlyList<decimal> sorted, double p)
    {
        if (sorted.Count == 1) return sorted[0];
        var rank = p * (sorted.Count - 1);
        var lower = (int)Math.Floor(rank);
        var upper = (int)Math.Ceiling(rank);
        var weight = (decimal)(rank - lower);
        return sorted[lower] + (sorted[upper] - sorted[lower]) * weight;
    }

    private static decimal RoundToHundred(decimal value) => Math.Round(value / 100m) * 100m;
}
