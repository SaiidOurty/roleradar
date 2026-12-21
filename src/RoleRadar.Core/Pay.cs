namespace RoleRadar.Core;

/// <summary>
/// Pay arithmetic shared by every feature: which figures are day rates, midpoints, percentiles and rounding.
/// Anything that reads or summarises a salary goes through here, so the rules live in one place.
/// </summary>
public static class Pay
{
    /// <summary>
    /// With no stated period, figures above this are annual salaries and those up to it day rates (or hourly, up to
    /// <see cref="HourlyRateCeiling"/>). Only a fallback: the board's stated period always wins (<see cref="Of"/>).
    /// </summary>
    public const decimal DayRateCeiling = 2_000m;

    /// <summary>With no stated period, figures up to this are hourly rates (F5, #35).</summary>
    public const decimal HourlyRateCeiling = 150m;

    /// <summary>
    /// The fewest roles a pay statistic may be drawn from (F5, #35): below it a figure says more about one
    /// advertiser than about the market.
    /// </summary>
    public const int MinimumSample = 10;

    /// <summary>
    /// Bounds outside which a stated figure is implausible for its period (#35): left out of statistics, shown as stated.
    /// The hourly bound is £200 (#114): above it, "per hour" is almost always a day rate stated as hourly.
    /// </summary>
    public const decimal LowestPlausibleSalary = 5_000m, HighestPlausibleDayRate = 3_000m, HighestPlausibleHourlyRate = 200m;

    /// <summary>Whether a midpoint is plausible for its period (see <see cref="LowestPlausibleSalary"/>).</summary>
    public static bool IsPlausible(PayPeriod period, decimal midpoint) => period switch
    {
        PayPeriod.Year => midpoint >= LowestPlausibleSalary,
        PayPeriod.Day => midpoint <= HighestPlausibleDayRate,
        _ => midpoint <= HighestPlausibleHourlyRate,
    };

    /// <summary>
    /// The lower quartile, median and upper quartile of the values, each rounded to the nearest <paramref name="roundTo"/>
    /// (salaries to £500, day rates to <see cref="DayRateRounding"/>); null when there are fewer than <see cref="MinimumSample"/>.
    /// </summary>
    public static (decimal P25, decimal Median, decimal P75)? Quartiles(IEnumerable<decimal> values, decimal roundTo = SalaryRounding)
    {
        var sorted = values.Order().ToList();
        decimal At(double p) => Math.Round(Percentile(sorted, p) / roundTo) * roundTo;
        return sorted.Count < MinimumSample ? null : (At(0.25), At(0.5), At(0.75));
    }

    /// <summary>Salary figures are rounded to the nearest £500 (<see cref="Round"/>), day rates to the nearest £5.</summary>
    public const decimal SalaryRounding = 500m, DayRateRounding = 5m;

    public static decimal Midpoint((decimal Min, decimal Max) range) => (range.Min + range.Max) / 2;

    /// <summary>
    /// The pay period the job board states for an advert ("per annum", "per day", "per hour"); null when it doesn't
    /// say or says something else. Never guessed from the size of the figure.
    /// </summary>
    public static PayPeriod? PeriodOf(string? salaryType) => salaryType?.Trim().ToLowerInvariant() switch
    {
        "per annum" => PayPeriod.Year,
        "per day" => PayPeriod.Day,
        "per hour" => PayPeriod.Hour,
        _ => null,
    };

    /// <summary>
    /// An advert's stated pay and what it is per: the board's stated period, the one source of truth; only when it states
    /// none (or one the site doesn't use) is the period inferred from the figure's size: above <see cref="DayRateCeiling"/>
    /// a year, up to <see cref="HourlyRateCeiling"/> an hour, between them a day. Null when no pay is stated.
    /// </summary>
    public static StatedPay? Of(JobListing listing)
    {
        if (listing.SalaryRange is not { } range) return null;
        var stated = PeriodOf(listing.SalaryType);
        var mid = Midpoint(range);
        return new StatedPay(range.Min, range.Max,
            stated ?? (mid > DayRateCeiling ? PayPeriod.Year : mid <= HourlyRateCeiling ? PayPeriod.Hour : PayPeriod.Day),
            stated is not null);
    }

    /// <summary>
    /// A role's stated pay from its adverts (see <see cref="RolePay"/>); null when none states pay. The range leaves out
    /// adverts implausible for the main period, unless every advert in it is.
    /// </summary>
    public static RolePay? OfRole(IEnumerable<JobListing> listings)
    {
        var paid = listings.Select(Of).OfType<StatedPay>().ToList();
        if (paid.Count == 0) return null;
        var main = paid.GroupBy(p => p.Period).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().ToList();
        var trusted = main.Where(p => p.Plausible).ToList();
        var range = trusted.Count > 0 ? trusted : main;
        return new RolePay(range.Min(p => p.Min), range.Max(p => p.Max), main[0].Period,
            PeriodStated: main.All(p => p.PeriodStated),
            MixedPeriods: paid.Select(p => p.Period).Distinct().Count() > 1,
            Plausible: trusted.Count > 0);
    }

    /// <summary>
    /// Linear-interpolated percentile of an already-sorted, non-empty list. The rank is rounded to 10 decimal places, so
    /// a percentile that falls on a value is that value exactly: 0.9 × 9 is 8.1, not the 8.0999… of floating point.
    /// </summary>
    public static decimal Percentile(IReadOnlyList<decimal> sorted, double p)
    {
        if (sorted.Count == 1) return sorted[0];
        var rank = Math.Round((decimal)p * (sorted.Count - 1), 10);
        var lower = (int)Math.Floor(rank);
        var upper = (int)Math.Ceiling(rank);
        var weight = rank - lower;
        return sorted[lower] + (sorted[upper] - sorted[lower]) * weight;
    }

    /// <summary>Median of the values, unrounded; null when there are none.</summary>
    public static decimal? Median(IEnumerable<decimal> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? null : Percentile(sorted, 0.5);
    }

    /// <summary>Pay figures are shown to the nearest £500: finer than that is noise in advertised salaries.</summary>
    public static decimal Round(decimal value) => Math.Round(value / SalaryRounding) * SalaryRounding;

    /// <summary>Estimates are given to the nearest £100.</summary>
    public static decimal RoundToHundred(decimal value) => Math.Round(value / 100m) * 100m;
}
