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

    /// <summary>A role's stated pay from its adverts (see <see cref="RolePay"/>); null when none states pay.</summary>
    public static RolePay? OfRole(IEnumerable<JobListing> listings)
    {
        var paid = listings.Select(Of).OfType<StatedPay>().ToList();
        if (paid.Count == 0) return null;
        var main = paid.GroupBy(p => p.Period).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First();
        return new RolePay(main.Min(p => p.Min), main.Max(p => p.Max), main.Key,
            PeriodStated: main.All(p => p.PeriodStated),
            MixedPeriods: paid.Select(p => p.Period).Distinct().Count() > 1);
    }

    /// <summary>An advert's annual salary midpoint; null for day and hourly rates and when no pay is stated.</summary>
    public static decimal? AnnualMidpoint(JobListing listing) => Of(listing) is { Period: PayPeriod.Year } pay ? pay.Midpoint : null;

    /// <summary>Linear-interpolated percentile of an already-sorted, non-empty list.</summary>
    public static decimal Percentile(IReadOnlyList<decimal> sorted, double p)
    {
        if (sorted.Count == 1) return sorted[0];
        var rank = p * (sorted.Count - 1);
        var lower = (int)Math.Floor(rank);
        var upper = (int)Math.Ceiling(rank);
        var weight = (decimal)(rank - lower);
        return sorted[lower] + (sorted[upper] - sorted[lower]) * weight;
    }

    /// <summary>Median of the values, unrounded; null when there are none.</summary>
    public static decimal? Median(IEnumerable<decimal> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? null : Percentile(sorted, 0.5);
    }

    /// <summary>Pay figures are shown to the nearest £500: finer than that is noise in advertised salaries.</summary>
    public static decimal Round(decimal value) => Math.Round(value / 500m) * 500m;

    /// <summary>Estimates are given to the nearest £100.</summary>
    public static decimal RoundToHundred(decimal value) => Math.Round(value / 100m) * 100m;
}
