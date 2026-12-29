namespace RoleRadar.Core;

/// <summary>
/// How many adverts state their pay: overall and by kind of advertiser (round 4, PR 12), each kind as the Advertisers page
/// labels it, so a job board or a training provider is never counted as a direct employer.
/// </summary>
public sealed record PayStatedSummary(int Adverts, int Stated, double Share, IReadOnlyList<PayStatedGroup> Groups)
{
    public double DirectShare => Of(AdvertiserKind.DirectEmployer);
    public double AgencyShare => Of(AdvertiserKind.Agency);

    private double Of(AdvertiserKind kind) => Groups.FirstOrDefault(g => g.Kind == kind)?.Share ?? 0;
}

/// <summary>One kind of advertiser's adverts and the share of them stating pay.</summary>
public sealed record PayStatedGroup(AdvertiserKind Kind, int Adverts, double Share);

/// <summary>
/// The share of one group's adverts that state pay. <paramref name="Share"/> is the average of each advertiser's own share,
/// so one firm with hundreds of near-identical adverts counts no more than any other.
/// </summary>
public sealed record PayStatedRow(string Label, int Adverts, int Advertisers, double Share);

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

    /// <summary>A skill needs adverts from at least this many advertisers before its share is ranked.</summary>
    public const int PayStatedMinimumAdvertisers = 5;

    /// <summary>The kinds shown, in order: direct employers and agencies always, the others when they have adverts.</summary>
    private static readonly AdvertiserKind[] GroupOrder =
        [AdvertiserKind.DirectEmployer, AdvertiserKind.Agency, AdvertiserKind.JobBoard, AdvertiserKind.TrainingOrUnclear, AdvertiserKind.Unknown];

    /// <param name="kindOf">Each advert's advertiser kind (<see cref="MarketSnapshot.KindOf"/>); null trusts the job board's flag.</param>
    public static PayStatedSummary PayStated(IReadOnlyList<RoleView> roles, Func<JobListing, AdvertiserKind>? kindOf = null)
    {
        kindOf ??= AdvertiserTypes.Plain;
        var adverts = AdvertsOf(roles);
        var byKind = adverts.ToLookup(kindOf);
        var groups = GroupOrder
            .Where(k => k is AdvertiserKind.DirectEmployer or AdvertiserKind.Agency || byKind[k].Any())
            .Select(k => new PayStatedGroup(k, byKind[k].Count(), ShareStated(byKind[k].ToList())))
            .ToList();
        return new(adverts.Count, adverts.Count(l => l.HasDisclosedSalary), ShareStated(adverts), groups);
    }

    /// <summary>
    /// How openly each skill's advertisers state pay, most open first. Each advertiser counts once: the share is the
    /// average of their own shares over the adverts that mention the skill, so a few bulk advertisers can't decide it.
    /// Only skills advertised by at least <paramref name="minAdvertisers"/> advertisers are ranked. An advert counts when its
    /// full text, read for skills, names the skill (round 4, PR 04).
    /// </summary>
    public static IReadOnlyList<PayStatedRow> PayStatedBySkill(IReadOnlyList<RoleView> roles, IReadOnlyList<Skill> skills,
        int minAdvertisers = PayStatedMinimumAdvertisers) =>
        skills
            .Select(s => (s.Name, Adverts: AdvertsOf(roles).Where(l => SkillNeeds.Names(l, s.Name)).ToList()))
            .Select(x => (x.Name, x.Adverts, ByAdvertiser: x.Adverts.Where(l => l.Company.Length > 0)
                .GroupBy(l => Text.PosterKey(l.Company)).Select(g => ShareStated(g.ToList())).ToList()))
            .Where(x => x.ByAdvertiser.Count >= minAdvertisers)
            .Select(x => new PayStatedRow(x.Name, x.Adverts.Count, x.ByAdvertiser.Count, x.ByAdvertiser.Average()))
            .OrderByDescending(r => r.Share).ThenByDescending(r => r.Advertisers).ThenBy(r => r.Label)
            .ToList();

    /// <summary>
    /// Advertisers with at least <paramref name="minAdverts"/> adverts, ranked by how many of them state pay:
    /// the most open first, ties to whoever advertises more. Reverse it for the least open.
    /// </summary>
    public static IReadOnlyList<AdvertiserReport> PayStatedByAdvertiser(IReadOnlyList<RoleView> roles,
        int minAdverts = PayStatedMinimumAdverts, Func<JobListing, AdvertiserKind>? kindOf = null) =>
        Advertisers(roles, minAdverts, kindOf: kindOf)
            .OrderBy(a => a.HiddenSalaryShare).ThenByDescending(a => a.Adverts).ThenBy(a => a.Name)
            .ToList();

    /// <summary>The least open advertisers: most hidden pay first, ties to whoever advertises more.</summary>
    public static IReadOnlyList<AdvertiserReport> PayHiddenByAdvertiser(IReadOnlyList<RoleView> roles,
        int minAdverts = PayStatedMinimumAdverts, Func<JobListing, AdvertiserKind>? kindOf = null) =>
        Advertisers(roles, minAdverts, kindOf: kindOf)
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
