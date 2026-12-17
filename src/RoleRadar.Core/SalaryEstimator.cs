namespace RoleRadar.Core;

/// <summary>
/// Estimates the likely salary of a "competitive salary" advert from similar roles that do disclose pay: one figure
/// per role, so six agencies posting one job count once. Day and hourly rates, and implausible figures, are left out.
/// </summary>
public static class SalaryEstimator
{
    /// <summary>A role's disclosed annual salary, with its title already tokenised and classified.</summary>
    public sealed record PoolEntry(IReadOnlySet<string> TitleTokens, Seniority Seniority, decimal Midpoint);

    /// <summary>
    /// The roles usable as salary evidence, prepared once: estimating every role then reuses
    /// the tokens instead of re-tokenising the whole pool per role.
    /// </summary>
    public static IReadOnlyList<PoolEntry> Prepare(IEnumerable<RoleCluster> pool) =>
        pool.Where(c => c.Pay?.AnnualMidpoint is not null)
            .Select(c => new PoolEntry(Text.TitleTokens(c.Title), SeniorityClassifier.FromTitle(c.Title), c.Pay!.AnnualMidpoint!.Value))
            .ToList();

    public static SalaryEstimate? Estimate(
        string title, IEnumerable<RoleCluster> pool, double minTitleSimilarity = 0.5) =>
        Estimate(title, Prepare(pool), minTitleSimilarity);

    /// <summary>Null when fewer than <see cref="Pay.MinimumSample"/> similar roles state a salary.</summary>
    public static SalaryEstimate? Estimate(
        string title, IReadOnlyList<PoolEntry> pool, double minTitleSimilarity = 0.5)
    {
        var targetTokens = Text.TitleTokens(title);
        var targetSeniority = SeniorityClassifier.FromTitle(title);

        var midpoints = pool
            .Where(x => x.Seniority == targetSeniority || x.Seniority == Seniority.Unknown || targetSeniority == Seniority.Unknown)
            .Where(x => Text.Jaccard(targetTokens, x.TitleTokens) >= minTitleSimilarity)
            .Select(x => x.Midpoint)
            .Order()
            .ToList();

        if (midpoints.Count < Pay.MinimumSample) return null;

        return new SalaryEstimate(
            Pay.RoundToHundred(Pay.Percentile(midpoints, 0.25)),
            Pay.RoundToHundred(Pay.Percentile(midpoints, 0.5)),
            Pay.RoundToHundred(Pay.Percentile(midpoints, 0.75)),
            midpoints.Count);
    }
}
