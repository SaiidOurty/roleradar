namespace RoleRadar.Core;

/// <summary>
/// How the pay on live adverts is stated: by which period, which side of the £2,000 size rule, where the two disagree,
/// how many roles mix periods and how many estimates rest on too few adverts. Logged on each rebuild, so changes to
/// the pay rules (#35) start from real numbers.
/// </summary>
public sealed record PayQuality(
    int AdvertsWithPay,
    int PerAnnum,
    int PerDay,
    int PerHour,
    int OtherPeriod,
    int NoPeriod,
    int AtOrBelowCutoff,
    int AboveCutoff,
    int PeriodDisagreesWithSize,
    int RolesWithPay,
    int RolesMixingPeriods,
    int Estimates,
    int EstimatesBelowMinimum,
    int Implausible)
{
    /// <summary>
    /// Measures live adverts (seen since <paramref name="liveSince"/>) and live roles. Roles are measured as the site
    /// builds them, from all their adverts.
    /// </summary>
    public static PayQuality Measure(IEnumerable<RoleView> roles, DateTimeOffset liveSince)
    {
        var live = roles.Where(r => r.Cluster.LastSeenAt >= liveSince).ToList();
        var adverts = live.SelectMany(r => r.Cluster.Listings)
            .Where(l => l.LastSeenAt >= liveSince && l.SalaryRange is not null)
            .DistinctBy(l => l.SourceKey)
            .Select(l => (Period: Pay.PeriodOf(l.SalaryType), Stated: l.SalaryType is not null, Small: Pay.Midpoint(l.SalaryRange!.Value) <= Pay.DayRateCeiling,
                Plausible: Pay.Of(l)!.Value.Plausible))
            .ToList();
        var paid = live.Where(r => r.Cluster.DisclosedSalary is not null).ToList();
        var estimates = live.Select(r => r.EstimatedSalary).OfType<SalaryEstimate>().ToList();

        return new PayQuality(
            AdvertsWithPay: adverts.Count,
            PerAnnum: adverts.Count(a => a.Period == PayPeriod.Year),
            PerDay: adverts.Count(a => a.Period == PayPeriod.Day),
            PerHour: adverts.Count(a => a.Period == PayPeriod.Hour),
            OtherPeriod: adverts.Count(a => a.Stated && a.Period is null),
            NoPeriod: adverts.Count(a => !a.Stated),
            AtOrBelowCutoff: adverts.Count(a => a.Small),
            AboveCutoff: adverts.Count(a => !a.Small),
            PeriodDisagreesWithSize: adverts.Count(a => a.Period == PayPeriod.Year ? a.Small : a.Period is PayPeriod.Day or PayPeriod.Hour && !a.Small),
            RolesWithPay: paid.Count,
            RolesMixingPeriods: paid.Count(r => r.Cluster.Pay!.MixedPeriods),
            Estimates: estimates.Count,
            EstimatesBelowMinimum: estimates.Count(e => e.SampleSize < Pay.MinimumSample),
            Implausible: adverts.Count(a => !a.Plausible));
    }
}
