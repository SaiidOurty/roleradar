using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>How one advertiser behaves across all the roles it has advertised.</summary>
public sealed record AdvertiserReport(
    string Key,
    string Name,
    PosterType Type,
    int Adverts,
    int Roles,
    int RepostedRoles,
    int SharedRoles,
    double HiddenSalaryShare,
    int AverageScore)
{
    public double RepostRate => Roles == 0 ? 0 : (double)RepostedRoles / Roles;

    /// <summary>Share of its roles that other advertisers were also advertising.</summary>
    public double SharedRate => Roles == 0 ? 0 : (double)SharedRoles / Roles;
}

public sealed record SkillCount(string Skill, int Roles, double Share);

public sealed record SalaryBucket(string Label, int Roles, decimal P25, decimal Median, decimal P75);

/// <summary>
/// What roles mentioning a skill pay compared with roles at the same level that don't mention it.
/// <paramref name="Roles"/> is how many salaried roles mention the skill and had a same-level comparison.
/// </summary>
public sealed record SkillPremium(string Skill, int Roles, decimal Median, decimal Premium);

/// <summary>A role its advertisers keep re-posting as new: a common sign of a ghost or hard-to-fill job.</summary>
public sealed record RepostedRole(RoleView Role, int Reposts, int Advertisers, DateTimeOffset FirstAdvertisedAt);

public sealed record MonthlySalary(DateOnly Month, int Roles, decimal Median);

public enum TimelineEventKind { FirstAdvert, NewAdvertiser, Repost, LastSeen }

public sealed record TimelineEvent(DateTimeOffset At, TimelineEventKind Kind, string Advertiser, string Detail);

public static partial class Insights
{
    /// <summary>Report cards for advertisers with at least <paramref name="minAdverts"/> adverts, most adverts first.</summary>
    public static IReadOnlyList<AdvertiserReport> Advertisers(IReadOnlyList<RoleView> roles, int minAdverts = 1) =>
        roles.SelectMany(r => r.Cluster.Listings.Where(l => l.Company.Length > 0).Select(l => (Role: r, Listing: l)))
            .GroupBy(x => Text.PosterKey(x.Listing.Company))
            .Select(g =>
            {
                var adverts = g.Select(x => x.Listing).DistinctBy(l => l.SourceKey).ToList();
                var itsRoles = g.Select(x => x.Role).Distinct().ToList();
                var type = adverts.GroupBy(l => l.PosterType).MaxBy(t => t.Count())!.Key;
                return new AdvertiserReport(
                    g.Key,
                    adverts.GroupBy(l => l.Company).MaxBy(n => n.Count())!.Key,
                    type,
                    adverts.Count,
                    itsRoles.Count,
                    itsRoles.Count(r => RepostsBy(r.Cluster, g.Key) > 0),
                    itsRoles.Count(r => r.Cluster.Posters.Count > 1),
                    (double)adverts.Count(l => !l.HasDisclosedSalary) / adverts.Count,
                    (int)Math.Round(itsRoles.Average(r => r.Signal.Score)));
            })
            .Where(a => a.Adverts >= minAdverts)
            .OrderByDescending(a => a.Adverts).ThenBy(a => a.Name)
            .ToList();

    /// <summary>
    /// Reposts by one advertiser, compared within each job board as <see cref="RoleCluster.RepostCount"/> does:
    /// an aggregator picking an advert up days later is not a repost.
    /// </summary>
    private static int RepostsBy(RoleCluster cluster, string posterKey) =>
        cluster.Listings.Where(l => Text.PosterKey(l.Company) == posterKey)
            .GroupBy(l => l.Source)
            .Sum(g =>
            {
                var posted = g.DistinctBy(l => l.SourceKey).Select(l => l.AdvertisedFrom).Order().ToList();
                return posted.Zip(posted.Skip(1)).Count(p => p.Second - p.First >= RoleCluster.RepostGap);
            });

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
    /// Pay premium per skill. Each salaried role that mentions the skill is compared with the median pay of roles at the
    /// same seniority that don't, and the premium is the median of those gaps. Matching on level matters: skills that
    /// mostly appear in senior adverts would otherwise look better paid just because senior roles are.
    /// Skills with fewer than <paramref name="minRoles"/> comparable roles are left out; levels with fewer than
    /// <paramref name="minBaseline"/> salaried roles without the skill can't be compared and are skipped.
    /// </summary>
    public static IReadOnlyList<SkillPremium> SkillPremiums(IReadOnlyList<RoleView> roles, IReadOnlyList<Skill> skills, int minRoles = 8, int minBaseline = 5)
    {
        var paid = roles.Select(r => (Role: r, Mid: RoleMidpoint(r))).Where(x => x.Mid is not null)
            .Select(x => (x.Role, Mid: x.Mid!.Value, Level: x.Role.Cluster.Seniority)).ToList();
        var result = new List<SkillPremium>();
        foreach (var skill in skills)
        {
            var mentions = paid.Select(x => x.Role.Cluster.Listings.Any(l => skill.Pattern.IsMatch(l.Title) || skill.Pattern.IsMatch(l.Description))).ToList();
            var with = paid.Where((_, i) => mentions[i]).ToList();
            if (with.Count < minRoles) continue;
            var baseline = paid.Where((_, i) => !mentions[i])
                .GroupBy(x => x.Level)
                .Where(g => g.Count() >= minBaseline)
                .ToDictionary(g => g.Key, g => SalaryEstimator.Percentile(g.Select(x => x.Mid).Order().ToList(), 0.5));
            var compared = with.Where(x => baseline.ContainsKey(x.Level)).ToList();
            if (compared.Count < minRoles) continue;
            var gaps = compared.Select(x => x.Mid - baseline[x.Level]).Order().ToList();
            result.Add(new SkillPremium(skill.Name, compared.Count,
                RoundPay(SalaryEstimator.Percentile(compared.Select(x => x.Mid).Order().ToList(), 0.5)),
                RoundPay(SalaryEstimator.Percentile(gaps, 0.5))));
        }
        return result.OrderByDescending(p => p.Premium).ThenByDescending(p => p.Roles).ThenBy(p => p.Skill).ToList();
    }


    /// <summary>
    /// The skills one role's adverts mention, most-mentioned first and then in the category's own order,
    /// so "Senior Software Engineer" can be shown as "C# · Azure · SQL Server".
    /// </summary>
    public static IReadOnlyList<string> StackOf(RoleCluster role, IReadOnlyList<Skill> skills, int max = 4) =>
        skills
            .Select((s, order) => (s.Name, Order: order, Adverts: role.Listings.Count(l => s.Pattern.IsMatch(l.Title) || s.Pattern.IsMatch(l.Description))))
            .Where(x => x.Adverts > 0)
            .OrderByDescending(x => x.Adverts).ThenBy(x => x.Order)
            .Take(max)
            .Select(x => x.Name)
            .ToList();

    /// <summary>Skills found in each role's titles and snippets, counted once per role.</summary>
    public static IReadOnlyList<SkillCount> Skills(IReadOnlyList<RoleView> roles, IReadOnlyList<Skill> skills)
    {
        if (roles.Count == 0) return [];
        return skills
            .Select(s => (Skill: s.Name, Roles: roles.Count(r => r.Cluster.Listings.Any(l =>
                s.Pattern.IsMatch(l.Title) || s.Pattern.IsMatch(l.Description)))))
            .Where(s => s.Roles > 0)
            .OrderByDescending(s => s.Roles).ThenBy(s => s.Skill)
            .Select(s => new SkillCount(s.Skill, s.Roles, (double)s.Roles / roles.Count))
            .ToList();
    }

    /// <summary>Advertised annual salary per role (midpoint), skipping day rates. One value per role.</summary>
    public static decimal? RoleMidpoint(RoleView r) =>
        r.Cluster.DisclosedSalary is { } s && (s.Min + s.Max) / 2 > 2_000m ? (s.Min + s.Max) / 2 : null;

    /// <summary>Median advertised annual salary across roles that state one; null when none do.</summary>
    public static decimal? MedianSalary(IReadOnlyList<RoleView> roles)
    {
        var sorted = roles.Select(RoleMidpoint).OfType<decimal>().Order().ToList();
        return sorted.Count == 0 ? null : RoundPay(SalaryEstimator.Percentile(sorted, 0.5));
    }

    public static IReadOnlyList<SalaryBucket> SalaryBySeniority(IReadOnlyList<RoleView> roles) =>
        Buckets(roles, r => r.Cluster.Seniority == Seniority.Unknown ? null : r.Cluster.Seniority.ToString(), 1)
            .OrderBy(b => Enum.Parse<Seniority>(b.Label)).ToList();

    /// <summary>Pay by town for towns with at least <paramref name="minRoles"/> salaried roles. Remote is its own place.</summary>
    public static IReadOnlyList<SalaryBucket> SalaryByPlace(IReadOnlyList<RoleView> roles, int minRoles = 3) =>
        Buckets(roles, r => r.Cluster.Locations.Count > 2 ? null : r.Cluster.Locations.FirstOrDefault(), minRoles)
            .OrderByDescending(b => b.Roles).ThenByDescending(b => b.Median).ToList();

    /// <summary>Advertised pay of roles that state how they are worked, in remote, hybrid, office order.</summary>
    public static IReadOnlyList<SalaryBucket> SalaryByWorkMode(IReadOnlyList<RoleView> roles, int minRoles = 3) =>
        Buckets(roles, r => r.Cluster.Arrangement.Mode == WorkMode.Unknown ? null : r.Cluster.Arrangement.ModeText.Split(',')[0], minRoles)
            .OrderBy(b => b.Label switch { "Remote" => 0, "Hybrid" => 1, _ => 2 }).ToList();

    public static IReadOnlyList<MonthlySalary> SalaryByMonth(IReadOnlyList<RoleView> roles) =>
        roles.Select(r => (Month: new DateOnly(r.Cluster.FirstAdvertisedAt.Year, r.Cluster.FirstAdvertisedAt.Month, 1), Mid: RoleMidpoint(r)))
            .Where(x => x.Mid is not null)
            .GroupBy(x => x.Month)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var sorted = g.Select(x => x.Mid!.Value).Order().ToList();
                return new MonthlySalary(g.Key, sorted.Count, RoundPay(SalaryEstimator.Percentile(sorted, 0.5)));
            })
            .ToList();

    private static IEnumerable<SalaryBucket> Buckets(IReadOnlyList<RoleView> roles, Func<RoleView, string?> label, int minRoles) =>
        roles.Select(r => (Label: label(r), Mid: RoleMidpoint(r)))
            .Where(x => x.Label is not null && x.Mid is not null)
            .GroupBy(x => x.Label!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() >= minRoles)
            .Select(g =>
            {
                var sorted = g.Select(x => x.Mid!.Value).Order().ToList();
                return new SalaryBucket(g.Key, sorted.Count,
                    RoundPay(SalaryEstimator.Percentile(sorted, 0.25)),
                    RoundPay(SalaryEstimator.Percentile(sorted, 0.5)),
                    RoundPay(SalaryEstimator.Percentile(sorted, 0.75)));
            });

    /// <summary>Pay figures are shown to the nearest £500: finer than that is noise in advertised salaries.</summary>
    public static decimal RoundPay(decimal value) => Math.Round(value / 500m) * 500m;

    /// <summary>
    /// The role's history, oldest first: its first advert, each further advertiser,
    /// each repost (same advertiser again after <see cref="RoleCluster.RepostGap"/>), and when it was last seen.
    /// </summary>
    public static IReadOnlyList<TimelineEvent> Timeline(RoleCluster cluster)
    {
        var events = new List<TimelineEvent>();
        var lastPostBy = new Dictionary<string, DateTimeOffset>();
        foreach (var l in cluster.Listings.DistinctBy(l => l.SourceKey).OrderBy(l => l.AdvertisedFrom).ThenBy(l => l.SourceKey, StringComparer.Ordinal))
        {
            var at = l.AdvertisedFrom;
            var key = Text.PosterKey(l.Company);
            var who = l.Company.Length > 0 ? l.Company : "Unnamed advertiser";
            if (events.Count == 0)
                events.Add(new(at, TimelineEventKind.FirstAdvert, who, $"First advert, on {l.Source}"));
            else if (!lastPostBy.TryGetValue(key, out var previous))
                events.Add(new(at, TimelineEventKind.NewAdvertiser, who, $"Also advertised by {who}"));
            else if (at - previous >= RoleCluster.RepostGap)
                events.Add(new(at, TimelineEventKind.Repost, who, $"Re-posted as new after {(int)(at - previous).TotalDays} days"));
            lastPostBy[key] = at;
        }
        if (events.Count > 0)
            events.Add(new(cluster.LastSeenAt, TimelineEventKind.LastSeen, "", "Last seen on a job board"));
        return events;
    }
}
