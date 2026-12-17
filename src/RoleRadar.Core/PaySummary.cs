namespace RoleRadar.Core;

/// <summary>
/// Pay across a set of roles in one period: how many roles, and the lower quartile, median and upper quartile, which are
/// null below <see cref="Pay.MinimumSample"/> roles (#35).
/// </summary>
public sealed record PaySummary(int Roles, decimal? P25, decimal? Median, decimal? P75)
{
    /// <summary>Summarises role midpoints, rounding the figures to the nearest <paramref name="roundTo"/>.</summary>
    public static PaySummary Of(IEnumerable<decimal> midpoints, decimal roundTo)
    {
        var values = midpoints.ToList();
        var figures = Pay.Quartiles(values, roundTo);
        return new PaySummary(values.Count, figures?.P25, figures?.Median, figures?.P75);
    }
}
