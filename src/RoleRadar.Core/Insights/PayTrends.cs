namespace RoleRadar.Core;

/// <summary>One week's pay figure of one kind: how many roles it's from, and their middle half and median.</summary>
public sealed record PayPoint(int Roles, decimal P25, decimal Median, decimal P75);

/// <summary>A week's annual pay and day rates, each null when there were too few roles to say (a gap, never a guess).</summary>
public sealed record PayTrendWeek(DateOnly Week, PayPoint? Annual, PayPoint? DayRate);

/// <param name="AnnualPoints">Weeks with an annual pay figure.</param>
/// <param name="DayRatePoints">Weeks with a day-rate figure.</param>
public sealed record PayTrend(IReadOnlyList<PayTrendWeek> Weeks, int AnnualPoints, int DayRatePoints)
{
    public bool ShowAnnual => AnnualPoints >= PayTrends.MinimumWeeks;
    public bool ShowDayRates => DayRatePoints >= PayTrends.MinimumWeeks;
}

/// <summary>
/// Pay over time (#118), from the daily pay history (#92): each week's latest recorded day, annual pay and day rates
/// kept apart. A week under <see cref="Pay.MinimumSample"/> roles is a gap. Backfilled days don't count: they were
/// rebuilt from the adverts that survived, so they lean towards the roles that lasted. Each kind of pay is only shown
/// once it has <see cref="MinimumWeeks"/> weekly figures, as a trend from fewer would read more into the data than it says.
/// </summary>
public static class PayTrends
{
    public const int MinimumWeeks = 8;
    public const int MaximumWeeks = 12;

    public static PayTrend ByWeek(IEnumerable<MarketDay> days)
    {
        var weeks = days.Where(d => !d.Backfilled && d.LiveAdverts > 0)
            .GroupBy(d => WeekStart(d.Day))
            .Select(g => g.MaxBy(d => d.Day)!)
            .OrderBy(d => d.Day)
            .TakeLast(MaximumWeeks)
            .Select(d => new PayTrendWeek(WeekStart(d.Day),
                Point(d.SalaryRoles, d.SalaryP25, d.MedianSalary, d.SalaryP75),
                Point(d.DayRateRoles, d.DayRateP25, d.DayRateMedian, d.DayRateP75)))
            .ToList();
        return new(weeks, weeks.Count(w => w.Annual is not null), weeks.Count(w => w.DayRate is not null));
    }

    private static PayPoint? Point(int? roles, decimal? p25, decimal? median, decimal? p75) =>
        roles >= Pay.MinimumSample && p25 is { } low && median is { } mid && p75 is { } high ? new(roles.Value, low, mid, high) : null;

    private static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
}
