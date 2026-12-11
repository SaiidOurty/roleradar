namespace RoleRadar.Core;

/// <summary>How many adverts state their pay: overall, from direct employers and from agencies.</summary>
public sealed record PayStatedSummary(int Adverts, int Stated, double Share, double DirectShare, double AgencyShare);

/// <summary>The share of one group's adverts that state pay.</summary>
public sealed record PayStatedRow(string Label, int Adverts, double Share);

/// <summary>The share of live adverts stating pay in the week starting <paramref name="Week"/> (a Monday).</summary>
public sealed record PayStatedWeek(DateOnly Week, double Share);

/// <summary>
/// Pay transparency: who says what they pay. Counted per advert, like the daily history, so an advertiser hiding pay
/// on twelve adverts weighs twelve times. "Stated" means the advertiser gave it, not a job board's guess.
/// </summary>
public static partial class Insights
{
    /// <summary>Fewer adverts than this and a group's share is too noisy to rank.</summary>
    public const int PayStatedMinimumAdverts = 10;

    public static PayStatedSummary PayStated(IReadOnlyList<RoleView> roles)
    {
        var adverts = AdvertsOf(roles);
        var stated = adverts.Count(l => l.HasDisclosedSalary);
        return new(adverts.Count, stated, ShareStated(adverts),
            ShareStated(adverts.Where(l => l.PosterType == PosterType.DirectEmployer).ToList()),
            ShareStated(adverts.Where(l => l.PosterType == PosterType.Agency).ToList()));
    }

    /// <summary>Each skill's adverts that state pay, most open first, for skills with enough adverts to compare.</summary>
    public static IReadOnlyList<PayStatedRow> PayStatedBySkill(IReadOnlyList<RoleView> roles, IReadOnlyList<Skill> skills,
        int minAdverts = PayStatedMinimumAdverts) =>
        skills
            .Select(s => (s.Name, Adverts: AdvertsOf(roles.Where(r => s.IsMentionedBy(r.Cluster)))))
            .Where(x => x.Adverts.Count >= minAdverts)
            .Select(x => new PayStatedRow(x.Name, x.Adverts.Count, ShareStated(x.Adverts)))
            .OrderByDescending(r => r.Share).ThenByDescending(r => r.Adverts).ThenBy(r => r.Label)
            .ToList();

    /// <summary>
    /// Advertisers with at least <paramref name="minAdverts"/> adverts, ranked by how many of them state pay:
    /// the most open first, ties to whoever advertises more. Reverse it for the least open.
    /// </summary>
    public static IReadOnlyList<AdvertiserReport> PayStatedByAdvertiser(IReadOnlyList<RoleView> roles,
        int minAdverts = PayStatedMinimumAdverts) =>
        Advertisers(roles, minAdverts)
            .OrderBy(a => a.HiddenSalaryShare).ThenByDescending(a => a.Adverts).ThenBy(a => a.Name)
            .ToList();

    /// <summary>The least open advertisers: most hidden pay first, ties to whoever advertises more.</summary>
    public static IReadOnlyList<AdvertiserReport> PayHiddenByAdvertiser(IReadOnlyList<RoleView> roles,
        int minAdverts = PayStatedMinimumAdverts) =>
        Advertisers(roles, minAdverts)
            .OrderByDescending(a => a.HiddenSalaryShare).ThenByDescending(a => a.Adverts).ThenBy(a => a.Name)
            .ToList();

    /// <summary>
    /// The share stating pay week by week, from the daily history: each week's latest recorded day, oldest first.
    /// A week with no recorded day is left out rather than guessed.
    /// </summary>
    public static IReadOnlyList<PayStatedWeek> PayStatedByWeek(IEnumerable<MarketDay> days, int weeks = 12) =>
        days.Where(d => d.LiveAdverts > 0)
            .GroupBy(d => WeekStart(d.Day))
            .Select(g => new PayStatedWeek(g.Key, 1 - g.MaxBy(d => d.Day)!.HiddenSalaryShare))
            .OrderBy(w => w.Week)
            .TakeLast(weeks)
            .ToList();

    private static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private static List<JobListing> AdvertsOf(IEnumerable<RoleView> roles) =>
        roles.SelectMany(r => r.Cluster.Listings).DistinctBy(l => l.SourceKey).ToList();

    private static double ShareStated(IReadOnlyCollection<JobListing> adverts) =>
        adverts.Count == 0 ? 0 : (double)adverts.Count(l => l.HasDisclosedSalary) / adverts.Count;
}
