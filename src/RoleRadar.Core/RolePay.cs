namespace RoleRadar.Core;

/// <summary>
/// A role's stated pay (<see cref="Pay.OfRole"/>): the range across its adverts in its main period, the period most of
/// them use (a year wins a tie, then a day). Adverts in another period are left out of the range.
/// </summary>
/// <param name="PeriodStated">Every advert in the main period states it; otherwise it is inferred from the figures.</param>
/// <param name="MixedPeriods">Its adverts' pay is in more than one period.</param>
/// <param name="Plausible">The range is plausible for its period; an implausible one is shown but left out of statistics.</param>
public sealed record RolePay(decimal Min, decimal Max, PayPeriod Period, bool PeriodStated, bool MixedPeriods, bool Plausible = true)
{
    /// <summary>The midpoint statistics use for <paramref name="period"/>; null for another period or an implausible figure.</summary>
    public decimal? MidpointFor(PayPeriod period) => Period == period && Plausible ? (Min + Max) / 2 : null;

    /// <summary>The annual salary midpoint statistics use; null for day and hourly rates and implausible figures.</summary>
    public decimal? AnnualMidpoint => MidpointFor(PayPeriod.Year);
}
