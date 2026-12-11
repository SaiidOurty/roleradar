namespace RoleRadar.Core;

/// <summary>
/// Estimates the likely salary of a "competitive salary" advert from similar
/// adverts that do disclose pay. Day rates (contract roles) are excluded.
/// </summary>
public static class SalaryEstimator
{
    public const int MinimumSample = 3;

    /// <summary>A disclosed annual salary, with its title already tokenised and classified.</summary>
    public sealed record PoolEntry(IReadOnlySet<string> TitleTokens, Seniority Seniority, (string Poster, string Title) Key, decimal Midpoint);

    /// <summary>
    /// The adverts usable as salary evidence, prepared once: estimating every role then reuses
    /// the tokens instead of re-tokenising the whole pool per role.
    /// </summary>
    public static IReadOnlyList<PoolEntry> Prepare(IEnumerable<JobListing> pool) =>
        pool.Select(l => (Listing: l, Mid: Pay.AnnualMidpoint(l.SalaryRange)))
            .Where(x => x.Mid is not null)
            .Select(x => new PoolEntry(
                Text.TitleTokens(x.Listing.Title),
                SeniorityClassifier.FromTitle(x.Listing.Title),
                (Text.PosterKey(x.Listing.Company), x.Listing.Title.ToLowerInvariant()),
                x.Mid!.Value))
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
            Pay.RoundToHundred(Pay.Percentile(midpoints, 0.25)),
            Pay.RoundToHundred(Pay.Percentile(midpoints, 0.5)),
            Pay.RoundToHundred(Pay.Percentile(midpoints, 0.75)),
            midpoints.Count);
    }
}
