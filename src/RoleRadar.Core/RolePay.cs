namespace RoleRadar.Core;

/// <summary>
/// A role's stated pay (<see cref="Pay.OfRole"/>): the range across its adverts in its main period, the period most of
/// them use (a year wins a tie, then a day). Adverts in another period are left out of the range.
/// </summary>
/// <param name="PeriodStated">Every advert in the main period states it; otherwise it is inferred from the figures.</param>
/// <param name="MixedPeriods">Its adverts' pay is in more than one period.</param>
public sealed record RolePay(decimal Min, decimal Max, PayPeriod Period, bool PeriodStated, bool MixedPeriods);
