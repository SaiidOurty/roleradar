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
        var clusters = DuplicateClusterer.Cluster(listings, options);
        var salaryPool = SalaryEstimator.Prepare(listings);

        var roles = clusters
            .Select(c => new RoleView(
                c,
                SignalScorer.Score(c, now),
                c.DisclosedSalary is null ? SalaryEstimator.Estimate(c.Title, salaryPool) : null))
            .ToList();

        var total = listings.Count;
        var stats = new MarketStats(
            TotalListings: total,
            UniqueRoles: clusters.Count,
            DuplicateShare: total == 0 ? 0 : 1 - (double)clusters.Count / total,
            AgencyShare: total == 0 ? 0 : (double)listings.Count(l => l.PosterType == PosterType.Agency) / total,
            HiddenSalaryShare: total == 0 ? 0 : (double)listings.Count(l => !l.HasDisclosedSalary) / total,
            RepostedRoles: clusters.Count(c => c.RepostCount > 0),
            MultiAgencyRoles: clusters.Count(c => c.AgencyPosterCount >= 2));

        return new MarketSnapshot(now, stats, roles);
    }
}
