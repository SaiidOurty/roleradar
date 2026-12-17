namespace RoleRadar.Core;

/// <summary>
/// One advert's stated pay and what it is per (<see cref="Pay.Of"/>): the board's stated period when it gives one
/// (<paramref name="PeriodStated"/>), otherwise inferred from the size of the figure.
/// </summary>
public readonly record struct StatedPay(decimal Min, decimal Max, PayPeriod Period, bool PeriodStated)
{
    public decimal Midpoint => (Min + Max) / 2;

    /// <summary>Whether the figure is plausible for its period (<see cref="Pay.IsPlausible"/>).</summary>
    public bool Plausible => Pay.IsPlausible(Period, Midpoint);
}
