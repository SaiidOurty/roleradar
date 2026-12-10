namespace RoleRadar.Core;

/// <summary>
/// Estimates the likely salary of a "competitive salary" advert from similar
/// adverts that do disclose pay. Day rates (contract roles) are excluded.
/// </summary>
public static class SalaryEstimator
{
    public const int MinimumSample = 3;
    private const decimal DayRateCeiling = 2_000m;

    /// <summary>A disclosed annual salary, with its title already tokenised and classified.</summary>
    public sealed record PoolEntry(IReadOnlySet<string> TitleTokens, Seniority Seniority, (string Poster, string Title) Key, decimal Midpoint);

    /// <summary>
    /// The adverts usable as salary evidence, prepared once: estimating every role then reuses
    /// the tokens instead of re-tokenising the whole pool per role.
    /// </summary>
    public static IReadOnlyList<PoolEntry> Prepare(IEnumerable<JobListing> pool) =>
        pool.Where(l => l.HasDisclosedSalary)
            .Select(l => (Listing: l, Mid: Midpoint(l)))
            .Where(x => x.Mid > DayRateCeiling)
            .Select(x => new PoolEntry(
                Text.TitleTokens(x.Listing.Title),
                SeniorityClassifier.FromTitle(x.Listing.Title),
                (Text.PosterKey(x.Listing.Company), x.Listing.Title.ToLowerInvariant()),
                x.Mid))
            .ToList();

    public static SalaryEstimate? Estimate(
        string title, IEnumerable<JobListing> pool, double minTitleSimilarity = 0.5) =>
        Estimate(title, Prepare(pool), minTitleSimilarity);

    public static SalaryEstimate? Estimate(
        string title, IReadOnlyList<PoolEntry> pool, double minTitleSimilarity = 0.5)
    {
        var targetTokens = Text.TitleTokens(title);
        var targetSeniority = SeniorityClassifier.FromTitle(title);

        var midpoints = pool
            .Where(x => x.Seniority == targetSeniority || x.Seniority == Seniority.Unknown || targetSeniority == Seniority.Unknown)
            .Where(x => Text.Jaccard(targetTokens, x.TitleTokens) >= minTitleSimilarity)
            // One data point per advertiser + title so one agency posting 10 copies can't skew it.
            .DistinctBy(x => x.Key)
            .Select(x => x.Midpoint)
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
        var (min, max) = l.SalaryRange ?? (0, 0);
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
