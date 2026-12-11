namespace RoleRadar.Core;

/// <summary>
/// One day of the market, as it stood at the end of that day. Stored so that trends
/// ("new roles this week vs last") survive adverts being purged from the history window.
/// </summary>
public sealed class MarketDay
{
    public const string AllCategories = "all";

    public DateOnly Day { get; set; }

    /// <summary>Job category this row measures; <see cref="AllCategories"/> until categories exist.</summary>
    public string Category { get; set; } = AllCategories;

    public DateTimeOffset RecordedAt { get; set; }

    /// <summary>
    /// True when the row was rebuilt later from adverts' first and last sighting dates rather
    /// than recorded on the day. Rebuilt rows can only see adverts that were still stored.
    /// </summary>
    public bool Backfilled { get; set; }

    public int LiveAdverts { get; set; }
    public int LiveRoles { get; set; }
    public int NewRoles { get; set; }
    public int RepostedRoles { get; set; }
    public int MultiAgencyRoles { get; set; }
    public double DuplicateShare { get; set; }
    public double AgencyShare { get; set; }
    public double HiddenSalaryShare { get; set; }
    public decimal? MedianSalary { get; set; }

    /// <summary>Live roles mentioning each skill.</summary>
    public Dictionary<string, int> Skills { get; set; } = [];
}

public static class MarketHistory
{
    /// <summary>
    /// Measures the market at the end of <paramref name="day"/> (UTC): the adverts first seen by then
    /// and still seen within <paramref name="liveWindowDays"/> of it, grouped into roles.
    /// </summary>
    public static MarketDay Measure(
        IReadOnlyList<JobListing> listings, DateOnly day, int liveWindowDays,
        DateTimeOffset recordedAt, bool backfilled, ClusterOptions? options = null)
    {
        var dayStart = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var dayEnd = dayStart.AddDays(1);
        var liveFrom = dayEnd.AddDays(-liveWindowDays);

        var live = listings.Where(l => l.FirstSeenAt < dayEnd && l.LastSeenAt >= liveFrom).ToList();
        var snapshot = MarketAnalyzer.Analyze(live, dayEnd, options);
        var roles = snapshot.Roles;

        return new MarketDay
        {
            Day = day,
            RecordedAt = recordedAt,
            Backfilled = backfilled,
            LiveAdverts = live.Count,
            LiveRoles = roles.Count,
            NewRoles = roles.Count(r => r.Cluster.FirstSeenAt >= dayStart),
            RepostedRoles = snapshot.Stats.RepostedRoles,
            MultiAgencyRoles = snapshot.Stats.MultiAgencyRoles,
            DuplicateShare = Math.Round(snapshot.Stats.DuplicateShare, 4),
            AgencyShare = Math.Round(snapshot.Stats.AgencyShare, 4),
            HiddenSalaryShare = Math.Round(snapshot.Stats.HiddenSalaryShare, 4),
            MedianSalary = Insights.MedianSalary(roles),
            Skills = Insights.Skills(roles).ToDictionary(s => s.Skill, s => s.Roles),
        };
    }

    /// <summary>
    /// Days to rebuild: from the first day any stored advert was seen up to, but not including,
    /// <paramref name="today"/>, skipping days already recorded. At most <paramref name="maxDays"/>.
    /// </summary>
    public static IReadOnlyList<DateOnly> DaysToBackfill(
        IReadOnlyList<JobListing> listings, DateOnly today, IReadOnlySet<DateOnly> recorded, int maxDays)
    {
        if (listings.Count == 0) return [];
        var first = DateOnly.FromDateTime(listings.Min(l => l.FirstSeenAt).UtcDateTime);
        var start = first > today.AddDays(-maxDays) ? first : today.AddDays(-maxDays);
        var days = new List<DateOnly>();
        for (var d = start; d < today; d = d.AddDays(1))
        {
            if (!recorded.Contains(d)) days.Add(d);
        }
        return days;
    }
}
