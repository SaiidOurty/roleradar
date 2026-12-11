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

    private static int RepostsBy(RoleCluster cluster, string posterKey)
    {
        var posted = cluster.Listings.Where(l => Text.PosterKey(l.Company) == posterKey)
            .DistinctBy(l => l.SourceKey).Select(PostedOn).Order().ToList();
        return posted.Zip(posted.Skip(1)).Count(p => p.Second - p.First >= RoleCluster.RepostGap);
    }

    private static DateTimeOffset PostedOn(JobListing l) =>
        l.PostedAt is { } posted && posted < l.FirstSeenAt ? posted : l.FirstSeenAt;

    // Skills recognised in titles and advert snippets. Patterns are matched case-insensitively on word boundaries.
    private static readonly (string Skill, Regex Pattern)[] SkillPatterns =
    [
        ("Azure", Rx(@"\bazure\b")),
        ("AWS", Rx(@"\baws\b|amazon web services")),
        ("SQL Server", Rx(@"\bsql server\b|\bmssql\b|\bt-?sql\b")),
        ("PostgreSQL", Rx(@"\bpostgres(ql)?\b")),
        ("Entity Framework", Rx(@"\bentity framework\b|\bef core\b")),
        ("React", Rx(@"\breact(\.?js)?\b")),
        ("Angular", Rx(@"\bangular(js)?\b")),
        ("Vue", Rx(@"\bvue(\.?js)?\b")),
        ("TypeScript", Rx(@"\btypescript\b")),
        ("JavaScript", Rx(@"\bjavascript\b")),
        ("Blazor", Rx(@"\bblazor\b")),
        ("ASP.NET Core", Rx(@"\basp\.?net\b")),
        ("Web API / REST", Rx(@"\bweb ?apis?\b|\brest(ful)?\b")),
        ("Microservices", Rx(@"\bmicro-?services?\b")),
        ("Docker", Rx(@"\bdocker\b|\bcontaineris")),
        ("Kubernetes", Rx(@"\bkubernetes\b|\bk8s\b|\baks\b")),
        ("CI/CD", Rx(@"\bci ?/ ?cd\b|\bdevops\b|github actions|azure pipelines")),
        ("Terraform / IaC", Rx(@"\bterraform\b|\bbicep\b|infrastructure as code")),
        ("Messaging", Rx(@"\brabbitmq\b|\bkafka\b|service bus|\bmasstransit\b")),
        ("Redis", Rx(@"\bredis\b")),
        ("MongoDB / NoSQL", Rx(@"\bmongo(db)?\b|\bnosql\b|\bcosmos ?db\b")),
        ("MAUI / Xamarin", Rx(@"\bmaui\b|\bxamarin\b")),
        ("WPF / WinForms", Rx(@"\bwpf\b|\bwin ?forms\b")),
        ("Unit testing", Rx(@"\bunit test|\btdd\b|\bxunit\b|\bnunit\b")),
        ("AI / LLMs", Rx(@"\bllms?\b|\bgenerative ai\b|\bgen ?ai\b|\bopenai\b|\bmachine learning\b|\bai\b")),
    ];

    private static Regex Rx(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Skills found in each role's titles and snippets, counted once per role.</summary>
    public static IReadOnlyList<SkillCount> Skills(IReadOnlyList<RoleView> roles)
    {
        if (roles.Count == 0) return [];
        return SkillPatterns
            .Select(s => (s.Skill, Roles: roles.Count(r => r.Cluster.Listings.Any(l =>
                s.Pattern.IsMatch(l.Title) || s.Pattern.IsMatch(l.Description)))))
            .Where(s => s.Roles > 0)
            .OrderByDescending(s => s.Roles).ThenBy(s => s.Skill)
            .Select(s => new SkillCount(s.Skill, s.Roles, (double)s.Roles / roles.Count))
            .ToList();
    }

    /// <summary>Advertised annual salary per role (midpoint), skipping day rates. One value per role.</summary>
    private static decimal? RoleMidpoint(RoleView r) =>
        r.Cluster.DisclosedSalary is { } s && (s.Min + s.Max) / 2 > 2_000m ? (s.Min + s.Max) / 2 : null;

    /// <summary>Median advertised annual salary across roles that state one; null when none do.</summary>
    public static decimal? MedianSalary(IReadOnlyList<RoleView> roles)
    {
        var sorted = roles.Select(RoleMidpoint).OfType<decimal>().Order().ToList();
        return sorted.Count == 0 ? null : Round(SalaryEstimator.Percentile(sorted, 0.5));
    }

    public static IReadOnlyList<SalaryBucket> SalaryBySeniority(IReadOnlyList<RoleView> roles) =>
        Buckets(roles, r => r.Cluster.Seniority == Seniority.Unknown ? null : r.Cluster.Seniority.ToString(), 1)
            .OrderBy(b => Enum.Parse<Seniority>(b.Label)).ToList();

    /// <summary>Pay by town for towns with at least <paramref name="minRoles"/> salaried roles. Remote is its own place.</summary>
    public static IReadOnlyList<SalaryBucket> SalaryByPlace(IReadOnlyList<RoleView> roles, int minRoles = 3) =>
        Buckets(roles, r => r.Cluster.Locations.Count > 2 ? null : r.Cluster.Location.Trim() is { Length: > 0 } place ? place : null, minRoles)
            .OrderByDescending(b => b.Roles).ThenByDescending(b => b.Median).ToList();

    public static IReadOnlyList<MonthlySalary> SalaryByMonth(IReadOnlyList<RoleView> roles) =>
        roles.Select(r => (Month: new DateOnly(r.Cluster.FirstSeenAt.Year, r.Cluster.FirstSeenAt.Month, 1), Mid: RoleMidpoint(r)))
            .Where(x => x.Mid is not null)
            .GroupBy(x => x.Month)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var sorted = g.Select(x => x.Mid!.Value).Order().ToList();
                return new MonthlySalary(g.Key, sorted.Count, Round(SalaryEstimator.Percentile(sorted, 0.5)));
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
                    Round(SalaryEstimator.Percentile(sorted, 0.25)),
                    Round(SalaryEstimator.Percentile(sorted, 0.5)),
                    Round(SalaryEstimator.Percentile(sorted, 0.75)));
            });

    private static decimal Round(decimal value) => Math.Round(value / 500m) * 500m;

    /// <summary>
    /// The role's history, oldest first: its first advert, each further advertiser,
    /// each repost (same advertiser again after <see cref="RoleCluster.RepostGap"/>), and when it was last seen.
    /// </summary>
    public static IReadOnlyList<TimelineEvent> Timeline(RoleCluster cluster)
    {
        var events = new List<TimelineEvent>();
        var lastPostBy = new Dictionary<string, DateTimeOffset>();
        foreach (var l in cluster.Listings.DistinctBy(l => l.SourceKey).OrderBy(PostedOn).ThenBy(l => l.SourceKey, StringComparer.Ordinal))
        {
            var at = PostedOn(l);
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
