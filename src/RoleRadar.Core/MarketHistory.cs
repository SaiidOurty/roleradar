namespace RoleRadar.Core;

/// <summary>
/// One day of the market, as it stood at the end of that day. Stored so that trends
/// ("new roles this week vs last") survive adverts being purged from the history window.
/// </summary>
public sealed class MarketDay
{
    public const string AllCategories = Categories.AllKey;

    public DateOnly Day { get; set; }

    /// <summary>A <see cref="JobCategory"/> key, or <see cref="AllCategories"/> for the whole market.</summary>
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
    /// <summary>Median advertised annual salary (<see cref="Insights.AnnualPay"/>); null below the minimum sample.</summary>
    public decimal? MedianSalary { get; set; }

    // Pay history (#35), kept for trends; annual pay and day rates apart. The counts are null on rows recorded before
    // they were measured and on rebuilt (Backfilled) rows, which would be survivor-biased (not "no roles"); the
    // figures are null below Pay.MinimumSample roles.
    public int? SalaryRoles { get; set; }
    public decimal? SalaryP25 { get; set; }
    public decimal? SalaryP75 { get; set; }
    public int? DayRateRoles { get; set; }
    public decimal? DayRateP25 { get; set; }
    public decimal? DayRateMedian { get; set; }
    public decimal? DayRateP75 { get; set; }

    /// <summary>Live roles mentioning each skill.</summary>
    public Dictionary<string, int> Skills { get; set; } = [];
}

public static class MarketHistory
{
    /// <summary>
    /// Measures the market at the end of <paramref name="day"/> (UTC): the adverts first seen by then and
    /// still seen within <paramref name="liveWindowDays"/> of it, grouped into roles. Returns one row for
    /// the whole market and one per category that has live roles.
    /// </summary>
    public static IReadOnlyList<MarketDay> Measure(
        IReadOnlyList<JobListing> listings, DateOnly day, int liveWindowDays,
        DateTimeOffset recordedAt, bool backfilled, ClusterOptions? options = null)
    {
        var dayStart = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var dayEnd = dayStart.AddDays(1);
        var liveFrom = dayEnd.AddDays(-liveWindowDays);

        var live = listings.Where(l => l.FirstSeenAt < dayEnd && l.LastSeenAt >= liveFrom && !AdvertClosure.IsClosed(l, dayEnd)).ToList();
        var snapshot = MarketAnalyzer.Analyze(live, dayEnd, options);

        MarketDay Row(string category, MarketStats stats, IReadOnlyList<RoleView> roles, IReadOnlyList<Skill> skills)
        {
            var annual = Insights.AnnualPay(roles);
            // A rebuilt day only sees adverts that were still stored, so its pay would lean towards the ones that
            // survived: pay history is left empty rather than biased (#91). MedianSalary keeps its earlier behaviour.
            var history = backfilled ? null : annual;
            var dayRates = backfilled ? null : Insights.DayRates(roles);
            return new()
            {
                Day = day,
                Category = category,
                RecordedAt = recordedAt,
                Backfilled = backfilled,
                LiveAdverts = stats.TotalListings,
                LiveRoles = roles.Count,
                NewRoles = roles.Count(r => r.Cluster.FirstAdvertisedAt >= dayStart),
                RepostedRoles = stats.RepostedRoles,
                MultiAgencyRoles = stats.MultiAgencyRoles,
                DuplicateShare = Math.Round(stats.DuplicateShare, 4),
                AgencyShare = Math.Round(stats.AgencyShare, 4),
                HiddenSalaryShare = Math.Round(stats.HiddenSalaryShare, 4),
                MedianSalary = annual.Median,
                SalaryRoles = history?.Roles,
                SalaryP25 = history?.P25,
                SalaryP75 = history?.P75,
                DayRateRoles = dayRates?.Roles,
                DayRateP25 = dayRates?.P25,
                DayRateMedian = dayRates?.Median,
                DayRateP75 = dayRates?.P75,
                Skills = Insights.SkillsInTitlesAndSnippets(roles, skills).ToDictionary(s => s.Skill, s => s.Roles),
            };
        }

        var rows = new List<MarketDay> { Row(MarketDay.AllCategories, snapshot.Stats, snapshot.Roles, Categories.AllSkills) };
        foreach (var category in Categories.All)
        {
            var roles = snapshot.RolesIn(category.Key).ToList();
            if (roles.Count > 0) rows.Add(Row(category.Key, snapshot.StatsFor(category.Key), roles, category.Skills));
        }
        return rows;
    }

    /// <summary>
    /// Days to rebuild: those before <paramref name="today"/> with no row at all, from the first day any
    /// stored advert was seen. At most
    /// <paramref name="maxDays"/> back. A day that has any row is never rebuilt, so history recorded
    /// on the day is never mixed with rebuilt rows.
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
