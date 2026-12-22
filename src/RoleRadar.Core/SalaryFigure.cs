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

    /// <summary>The role's pay in words, as the feed and page descriptions give it: "£60,000–£70,000/year", "around £55,000–£65,000 (estimated)" or "salary not stated".</summary>
    public static string Text(RoleView role) => Of(role) switch
    {
        null => "salary not stated",
        { Basis: PayBasis.Estimated } e => $"around £{e.Min:N0}–£{e.Max:N0}{e.Label}",
        var p => $"£{p.Min:N0}–£{p.Max:N0}{Per(p.Period)}{p.Label}",
    };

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
