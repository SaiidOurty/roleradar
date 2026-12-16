namespace RoleRadar.Core;

/// <summary>
/// Pay arithmetic shared by every feature: which figures are day rates, midpoints, percentiles and rounding.
/// Anything that reads or summarises a salary goes through here, so the rules live in one place.
/// </summary>
public static class Pay
{
    /// <summary>
    /// Figures up to this are contract day rates, not annual salaries. Day rates are left out of salary
    /// statistics, and a contract advert's pay at or below this marks it as a contract.
    /// </summary>
    public const decimal DayRateCeiling = 2_000m;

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

    /// <summary>The midpoint of a range when it is an annual salary; null for day rates.</summary>
    public static decimal? AnnualMidpoint((decimal Min, decimal Max)? range) =>
        range is { } r && Midpoint(r) is var mid && mid > DayRateCeiling ? mid : null;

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
