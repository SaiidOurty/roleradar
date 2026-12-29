namespace RoleRadar.Core;

/// <summary>
/// One job under Experience: its period (null when no date was read above its bullets) and its bullets. The latest job is
/// the ongoing one, else the one that ended last, else the one that started last (round 4, PR 09).
/// </summary>
public sealed record CvJob(CvDateRange? Period, IReadOnlyList<string> Bullets)
{
    /// <summary>The latest dated job, or null when no job has a date.</summary>
    public static CvJob? Latest(IEnumerable<CvJob> jobs) =>
        jobs.Where(j => j.Period is not null).MaxBy(j => CvDates.Recency(j.Period!));
}
