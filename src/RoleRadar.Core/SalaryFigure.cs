namespace RoleRadar.Core;

/// <summary>
/// The pay figure shown for a role, with what it's per and where it comes from. The one place pages, the feed and the
/// API decide that, so a figure reads the same everywhere (F5, #35).
/// </summary>
public sealed record SalaryFigure(decimal Min, decimal Max, PayPeriod Period, PayBasis Basis)
{
    /// <summary>The role's stated pay, or else its estimate; null when it has neither.</summary>
    public static SalaryFigure? Of(RoleView role) =>
        role.Cluster.Pay is { } pay ? new(pay.Min, pay.Max, pay.Period, pay.PeriodStated ? PayBasis.Advertised : PayBasis.Inferred)
        : role.EstimatedSalary is { } e ? new(e.P25, e.P75, PayPeriod.Year, PayBasis.Estimated)
        : null;

    /// <summary>"/year", "/day" or "/hour"; empty for no period.</summary>
    public static string Per(PayPeriod? period) => period switch
    {
        PayPeriod.Year => "/year",
        PayPeriod.Day => "/day",
        PayPeriod.Hour => "/hour",
        _ => "",
    };

    /// <summary>What follows the figure everywhere it's shown: " (inferred)", " (estimated)", or nothing when advertised.</summary>
    public string Label => Basis switch
    {
        PayBasis.Inferred => " (inferred)",
        PayBasis.Estimated => " (estimated)",
        _ => "",
    };

    /// <summary>The API's lower-case names: "advertised" | "inferred" | "estimated", and "year" | "day" | "hour".</summary>
    public string BasisName => Basis.ToString().ToLowerInvariant();

    /// <inheritdoc cref="BasisName"/>
    public string PeriodName => Period.ToString().ToLowerInvariant();
}
