namespace RoleRadar.Core;

public sealed record RoleView(RoleCluster Cluster, RoleSignal Signal, SalaryEstimate? EstimatedSalary);

public sealed record MarketStats(
    int TotalListings,
    int UniqueRoles,
    double DuplicateShare,
    double AgencyShare,
    double HiddenSalaryShare,
    int RepostedRoles,
    int MultiAgencyRoles);

public sealed record MarketSnapshot(DateTimeOffset GeneratedAt, MarketStats Stats, IReadOnlyList<RoleView> Roles);

/// <summary>Runs clustering, scoring and salary estimation over a set of listings.</summary>
public static class MarketAnalyzer
{
    public static MarketSnapshot Analyze(IReadOnlyList<JobListing> listings, DateTimeOffset now, ClusterOptions? options = null)
    {
        ReconcilePosterTypes(listings);
        var clusters = DuplicateClusterer.Cluster(listings, options);
        var salaryPool = SalaryEstimator.Prepare(listings);

        var roles = clusters
            .Select(c => new RoleView(
                c,
                SignalScorer.Score(c, now),
                c.DisclosedSalary is null ? SalaryEstimator.Estimate(c.Title, salaryPool) : null))
            .ToList();

        var total = listings.Count;
        // One advert mirrored on two job boards is one advert, not a duplicate of itself.
        var adverts = clusters.Sum(c => c.DistinctAdverts);
        var stats = new MarketStats(
            TotalListings: total,
            UniqueRoles: clusters.Count,
            DuplicateShare: adverts == 0 ? 0 : 1 - (double)clusters.Count / adverts,
            AgencyShare: total == 0 ? 0 : (double)listings.Count(l => l.PosterType == PosterType.Agency) / total,
            HiddenSalaryShare: total == 0 ? 0 : (double)listings.Count(l => !l.HasDisclosedSalary) / total,
            RepostedRoles: clusters.Count(c => c.RepostCount > 0),
            MultiAgencyRoles: clusters.Count(c => c.AgencyPosterCount >= 2));

        return new MarketSnapshot(now, stats, roles);
    }

    /// <summary>
    /// Reed says whether each advert came from an agency or the employer; aggregators such as
    /// Adzuna don't, so their adverts are guessed from the company name. Where Reed has already
    /// classified an advertiser, its answer is used for that advertiser's adverts on every board.
    /// </summary>
    public static void ReconcilePosterTypes(IReadOnlyList<JobListing> listings)
    {
        var known = listings
            .Where(l => l.Source == JobSource.Reed && l.PosterType != PosterType.Unknown)
            .GroupBy(l => Text.PosterKey(l.Company))
            .Where(g => g.Key.Length > 0)
            .ToDictionary(g => g.Key, g => g.CountBy(l => l.PosterType).MaxBy(kv => kv.Value).Key);

        foreach (var l in listings)
        {
            if (l.Source != JobSource.Reed && known.TryGetValue(Text.PosterKey(l.Company), out var type))
                l.PosterType = type;
        }
    }
}
