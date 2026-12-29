namespace RoleRadar.Core;

/// <summary>What kind of advertiser posted a job, as Role Radar shows it (round 3, PR 06).</summary>
public enum AdvertiserKind
{
    Unknown,
    Agency,
    DirectEmployer,

    /// <summary>A job board or aggregator reposting adverts: the employer isn't named.</summary>
    JobBoard,

    /// <summary>Mostly training schemes, or a very new company posting in bulk: not clearly an employer.</summary>
    TrainingOrUnclear,
}

/// <summary>
/// Labels advertisers more carefully than the job board's own "posted by employer" flag (round 3, PR 06): eFinancialCareers
/// is a job board, and ITOL Recruit (782 adverts for 22 roles, registered Oct 2026, trainee schemes) isn't plainly an
/// employer. Only names and counts Role Radar already holds are used; nothing is guessed beyond the rules below.
/// </summary>
public static class AdvertiserTypes
{
    /// <summary>
    /// Job boards and aggregators that post on Reed under their own name. Kept short and documented: add a board here
    /// only when its adverts are seen on Role Radar under its name.
    /// </summary>
    public static readonly IReadOnlyList<string> KnownJobBoards =
    [
        "eFinancialCareers", "CV-Library", "Totaljobs", "CWJobs", "Jobsite", "Technojobs", "Jobserve", "Indeed", "Adzuna",
        "Glassdoor", "Monster", "Jooble", "Talent.com", "Guardian Jobs", "Dice", "Welcome to the Jungle", "Otta",
    ];

    private static readonly HashSet<string> BoardKeys = KnownJobBoards.Select(Text.PosterKey).ToHashSet(StringComparer.Ordinal);

    /// <summary>More adverts per role than this, over at least <see cref="HighVolumeMinAdverts"/> adverts, is high volume.</summary>
    public const int HighVolumeRatio = 10;

    /// <summary>The fewest adverts that can make an advertiser high volume: a few repeats of one job say little.</summary>
    public const int HighVolumeMinAdverts = 30;

    /// <summary>The window adverts are counted over for the high-volume flag.</summary>
    public static readonly TimeSpan VolumeWindow = TimeSpan.FromDays(120);

    /// <summary>A company younger than this posting in bulk isn't plainly an employer.</summary>
    public const int YoungCompanyMonths = 6;

    /// <summary>Over this share of roles being training schemes makes an advertiser a training provider.</summary>
    public const double TrainingShare = 0.5;

    public static bool IsJobBoard(string? advertiser) => BoardKeys.Contains(Text.PosterKey(advertiser));

    /// <summary>Over <see cref="HighVolumeRatio"/> adverts per role, with at least <see cref="HighVolumeMinAdverts"/> adverts.</summary>
    public static bool IsHighVolume(int adverts, int roles) =>
        roles > 0 && adverts >= HighVolumeMinAdverts && adverts > HighVolumeRatio * roles;

    /// <summary>
    /// The kind of advertiser: a known job board; else, unless it says it's an agency, a training provider or unclear
    /// employer when most of its roles are training schemes or it's a company under six months old posting in bulk; else
    /// what the job board says.
    /// </summary>
    public static AdvertiserKind Of(string advertiser, PosterType posted, double trainingShare, bool highVolume, DateOnly? incorporatedOn, DateTimeOffset now)
    {
        if (IsJobBoard(advertiser)) return AdvertiserKind.JobBoard;
        if (posted != PosterType.Agency)
        {
            var young = incorporatedOn is { } born && born > DateOnly.FromDateTime(now.UtcDateTime).AddMonths(-YoungCompanyMonths);
            if (trainingShare > TrainingShare || (young && highVolume)) return AdvertiserKind.TrainingOrUnclear;
        }
        return posted switch
        {
            PosterType.Agency => AdvertiserKind.Agency,
            PosterType.DirectEmployer => AdvertiserKind.DirectEmployer,
            _ => AdvertiserKind.Unknown,
        };
    }

    /// <summary>
    /// One advert's kind when nothing is known about its advertiser's other adverts: a known job board, or what the job board
    /// says. Used only where the advertiser wasn't assessed, such as an advert with no advertiser name.
    /// </summary>
    public static AdvertiserKind Plain(JobListing advert) => Of(advert.Company, advert.PosterType, 0, false, null, DateTimeOffset.MinValue);

    /// <summary>
    /// One advertiser over its adverts and the roles they belong to (round 4, PR 12): its usual name and job board type,
    /// the high-volume flag over <see cref="VolumeWindow"/> back from <paramref name="now"/> (null: every advert counts),
    /// and its kind by <see cref="Of"/>.
    /// </summary>
    /// <param name="roles">Its roles, each with whether it's a training scheme (<see cref="TrainingScheme"/>).</param>
    public static (string Name, PosterType Posted, bool HighVolume, AdvertiserKind Kind) Assess(IReadOnlyList<JobListing> adverts,
        IReadOnlyList<(RoleCluster Cluster, bool Training)> roles, Func<string, CompanyRecord?>? company, DateTimeOffset? now)
    {
        var name = MostCommon(adverts, l => l.Company);
        var posted = MostCommon(adverts, l => l.PosterType);
        var from = now - VolumeWindow;
        var recentKeys = adverts.Where(l => from is null || l.FirstSeenAt >= from).Select(l => l.SourceKey).ToHashSet(StringComparer.Ordinal);
        var recentRoles = roles.Count(r => r.Cluster.Listings.Any(l => recentKeys.Contains(l.SourceKey)));
        var highVolume = IsHighVolume(recentKeys.Count, recentRoles);
        var kind = Of(name, posted, roles.Count == 0 ? 0 : (double)roles.Count(r => r.Training) / roles.Count, highVolume,
            company?.Invoke(name)?.IncorporatedOn, now ?? DateTimeOffset.UtcNow);
        return (name, posted, highVolume, kind);
    }

    /// <summary>
    /// Every named advertiser's kind over these roles, by <see cref="Text.PosterKey"/> (round 4, PR 12): worked out once per
    /// snapshot, so the Advertisers page, Insights and each role's score all say the same thing about an advertiser.
    /// </summary>
    public static Dictionary<string, AdvertiserKind> Kinds(IEnumerable<(RoleCluster Cluster, bool Training)> roles,
        Func<string, CompanyRecord?>? company, DateTimeOffset? now) =>
        roles.SelectMany(r => r.Cluster.Listings.Where(l => l.Company.Length > 0).Select(l => (Role: r, Listing: l)))
            .GroupBy(x => Text.PosterKey(x.Listing.Company))
            .ToDictionary(g => g.Key, g => Assess(g.Select(x => x.Listing).DistinctBy(l => l.SourceKey).ToList(),
                g.Select(x => x.Role).DistinctBy(r => r.Cluster).ToList(), company, now).Kind, StringComparer.Ordinal);

    private static T MostCommon<T>(IEnumerable<JobListing> adverts, Func<JobListing, T> value) =>
        adverts.GroupBy(value).MaxBy(g => g.Count())!.Key;
}
