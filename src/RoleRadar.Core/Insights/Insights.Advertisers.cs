namespace RoleRadar.Core;

/// <summary>How one advertiser behaves across all the roles it has advertised.</summary>
/// <param name="Kind">Agency, direct employer, job board or training provider (<see cref="AdvertiserTypes"/>, round 3, PR 06).</param>
/// <param name="HighVolume">Over ten adverts per role in the last 120 days (<see cref="AdvertiserTypes.IsHighVolume"/>).</param>
/// <param name="Jobs">Its roles once copies of one job in other towns are counted once (<see cref="AdvertCopies"/>, round 3, PR 03).</param>
public sealed record AdvertiserReport(
    string Key,
    string Name,
    PosterType Type,
    int Adverts,
    int Roles,
    int RepostedRoles,
    int SharedRoles,
    double HiddenSalaryShare,
    int AverageScore,
    AdvertiserKind Kind = AdvertiserKind.Unknown,
    bool HighVolume = false,
    int Jobs = 0)
{
    public double RepostRate => Roles == 0 ? 0 : (double)RepostedRoles / Roles;

    /// <summary>Share of its roles that other advertisers were also advertising.</summary>
    public double SharedRate => Roles == 0 ? 0 : (double)SharedRoles / Roles;
}

/// <summary>A role its advertisers keep re-posting as new: a common sign of a ghost or hard-to-fill job.</summary>
public sealed record RepostedRole(RoleView Role, int Reposts, int Advertisers, DateTimeOffset FirstAdvertisedAt);

/// <summary>An employer on the visa sponsor register and how many live roles it advertises itself.</summary>
public sealed record SponsorCount(string Name, int Roles);

/// <summary>Who advertises: report cards per advertiser, re-posting and visa sponsors.</summary>
public static partial class Insights
{
    /// <summary>Report cards for advertisers with at least <paramref name="minAdverts"/> adverts, most adverts first.</summary>
    /// <param name="company">The register entry for an advertiser, for its age; null when there's no register data.</param>
    /// <param name="now">When the figures are for; the high-volume window counts back from it. Null: every advert counts.</param>
    public static IReadOnlyList<AdvertiserReport> Advertisers(IReadOnlyList<RoleView> roles, int minAdverts = 1,
        Func<string, CompanyRecord?>? company = null, DateTimeOffset? now = null) =>
        roles.SelectMany(r => r.Cluster.Listings.Where(l => l.Company.Length > 0).Select(l => (Role: r, Listing: l)))
            .GroupBy(x => Text.PosterKey(x.Listing.Company))
            .Select(g =>
            {
                var adverts = g.Select(x => x.Listing).DistinctBy(l => l.SourceKey).ToList();
                var itsRoles = g.Select(x => x.Role).Distinct().ToList();
                var name = MostCommon(adverts, l => l.Company);
                var posted = MostCommon(adverts, l => l.PosterType);
                var from = now - AdvertiserTypes.VolumeWindow;
                var recent = adverts.Where(l => from is null || l.FirstSeenAt >= from).ToList();
                var recentKeys = recent.Select(l => l.SourceKey).ToHashSet(StringComparer.Ordinal);
                var recentRoles = itsRoles.Count(r => r.Cluster.Listings.Any(l => recentKeys.Contains(l.SourceKey)));
                var highVolume = AdvertiserTypes.IsHighVolume(recent.Count, recentRoles);
                var kind = AdvertiserTypes.Of(name, posted, (double)itsRoles.Count(r => r.TrainingScheme) / itsRoles.Count, highVolume,
                    company?.Invoke(name)?.IncorporatedOn, now ?? DateTimeOffset.UtcNow);
                return new AdvertiserReport(
                    g.Key,
                    name,
                    posted,
                    adverts.Count,
                    itsRoles.Count,
                    itsRoles.Count(r => RepostsBy(r.Cluster, g.Key) > 0),
                    itsRoles.Count(r => r.Cluster.Posters.Count > 1),
                    (double)adverts.Count(l => !l.HasDisclosedSalary) / adverts.Count,
                    (int)Math.Round(itsRoles.Average(r => r.Signal.Score)),
                    kind,
                    highVolume,
                    AdvertCopies.Collapse(itsRoles).Count);
            })
            .Where(a => a.Adverts >= minAdverts)
            .OrderByDescending(a => a.Adverts).ThenBy(a => a.Name)
            .ToList();

    private static T MostCommon<T>(IEnumerable<JobListing> adverts, Func<JobListing, T> value) =>
        adverts.GroupBy(value).MaxBy(g => g.Count())!.Key;

    /// <summary>Reposts of a role by one advertiser, by the same rule as <see cref="RoleCluster.RepostCount"/>.</summary>
    private static int RepostsBy(RoleCluster cluster, string posterKey) =>
        RoleCluster.CountReposts(cluster.Listings.Where(l => Text.PosterKey(l.Company) == posterKey));

    /// <summary>
    /// The ghost-job leaderboard: roles re-posted as new most often, then those advertised longest.
    /// Only roles re-posted at least <paramref name="minReposts"/> times are listed.
    /// </summary>
    public static IReadOnlyList<RepostedRole> MostReposted(IReadOnlyList<RoleView> roles, int take = 15, int minReposts = 1) =>
        roles.Where(r => r.Cluster.RepostCount >= minReposts)
            .Select(r => new RepostedRole(r, r.Cluster.RepostCount, r.Cluster.Posters.Count, r.Cluster.FirstAdvertisedAt))
            .OrderByDescending(x => x.Reposts).ThenBy(x => x.FirstAdvertisedAt).ThenBy(x => x.Role.Cluster.Key, StringComparer.Ordinal)
            .Take(take)
            .ToList();

    /// <summary>Advertisers that re-posted the most roles, then by re-post rate. Only those with a repost are listed.</summary>
    public static IReadOnlyList<AdvertiserReport> TopReposters(IReadOnlyList<RoleView> roles, int take = 10, int minRoles = 2) =>
        Advertisers(roles)
            .Where(a => a.RepostedRoles > 0 && a.Roles >= minRoles)
            .OrderByDescending(a => a.RepostedRoles).ThenByDescending(a => a.RepostRate).ThenBy(a => a.Name)
            .Take(take)
            .ToList();

    /// <summary>
    /// Employers able to sponsor a visa with the most roles they advertise themselves, most first.
    /// <paramref name="employerSponsor"/> is <see cref="MarketSnapshot.EmployerSponsor"/>.
    /// </summary>
    public static IReadOnlyList<SponsorCount> TopSponsors(IEnumerable<RoleView> roles, Func<JobListing, VisaSponsor?> employerSponsor, int take = 12) =>
        roles.Where(r => r.VisaSponsor)
            .SelectMany(r => r.Cluster.Listings
                .Where(l => employerSponsor(l) is { CanSponsor: true })
                .Select(l => (Key: VisaSponsors.Key(l.Company), l.Company, Role: r.Cluster.Key)))
            .GroupBy(x => x.Key)
            .Select(g => new SponsorCount(g.First().Company, g.Select(x => x.Role).Distinct().Count()))
            .OrderByDescending(x => x.Roles).ThenBy(x => x.Name)
            .Take(take)
            .ToList();
}
