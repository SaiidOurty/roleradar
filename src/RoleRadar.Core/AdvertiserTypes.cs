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
}
