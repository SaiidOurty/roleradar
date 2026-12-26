namespace RoleRadar.Core;

/// <summary>Pay of one group of salaried roles; the figures are null below <see cref="Pay.MinimumSample"/> roles.</summary>
public sealed record SalaryBucket(string Label, int Roles, decimal? P25, decimal? Median, decimal? P75);

/// <summary>Live roles in one category, with the shares hiding pay or from visa sponsors. Its pay is in <see cref="Insights.PayByCategory"/>.</summary>
public sealed record CategorySummary(JobCategory Category, int Roles, double HiddenSalaryShare, double SponsoredShare);

/// <summary>Advertised pay: per role, and summarised by category, level, region and working pattern (F5 PR 4).</summary>
public static partial class Insights
{
    /// <summary>Advertised annual salary per role (midpoint), skipping day rates and implausible figures. One value per role.</summary>
    public static decimal? RoleMidpoint(RoleView r) => r.Cluster.Pay?.AnnualMidpoint;

    /// <summary>
    /// The pay to compare a role on: its advertised salary, or the estimate when no advert states one.
    /// Null for day rates and for roles with neither.
    /// </summary>
    public static decimal? ComparablePay(RoleView r) =>
        RoleMidpoint(r) ?? (r.Cluster.DisclosedSalary is null ? r.EstimatedSalary?.Median : null);

    /// <summary>Median advertised annual salary across roles that state one; null below <see cref="Pay.MinimumSample"/>.</summary>
    public static decimal? MedianSalary(IReadOnlyList<RoleView> roles) => AnnualPay(roles).Median;

    /// <summary>Advertised annual salaries across the roles (one midpoint per role), for the daily history (#35).</summary>
    public static PaySummary AnnualPay(IEnumerable<RoleView> roles) =>
        PaySummary.Of(roles.Select(RoleMidpoint).OfType<decimal>(), Pay.SalaryRounding);

    /// <summary>Advertised day rates across the roles (one midpoint per role), kept apart from salaries.</summary>
    public static PaySummary DayRates(IEnumerable<RoleView> roles) =>
        PaySummary.Of(roles.Select(DayRateMidpoint).OfType<decimal>(), Pay.DayRateRounding);

    /// <summary>Every level with salaried roles; a level below the minimum keeps its row, without figures.</summary>
    public static IReadOnlyList<SalaryBucket> SalaryBySeniority(IReadOnlyList<RoleView> roles) =>
        Buckets(roles, r => r.Cluster.Seniority == Seniority.Unknown ? null : r.Cluster.Seniority.ToString())
            .OrderBy(b => Enum.Parse<Seniority>(b.Label)).ToList();

    /// <summary>Share of the salaried roles whose title names no level, so they're not in <see cref="SalaryBySeniority"/>.</summary>
    public static double SalariedWithoutLevelShare(IReadOnlyList<RoleView> roles) =>
        Share(roles.Where(r => RoleMidpoint(r) is not null).ToList(), r => r.Cluster.Seniority == Seniority.Unknown);

    /// <summary>
    /// Advertised salaries by region or nation (<see cref="UkRegions"/>), most roles first; fully remote roles are their
    /// own row. A role in more than 2 places, or in places in different regions, or not located, is left out.
    /// </summary>
    /// <param name="regionOf">The region a place name is in; null when it isn't located.</param>
    public static IReadOnlyList<SalaryBucket> SalaryByRegion(IReadOnlyList<RoleView> roles, Func<string, string?> regionOf)
    {
        var known = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        string? Region(string place) => known.TryGetValue(place, out var region) ? region : known[place] = regionOf(place);

        return Buckets(roles, r => RegionOfRole(r, Region))
            .OrderByDescending(b => b.Roles).ThenBy(b => b.Label, StringComparer.Ordinal).ToList();
    }

    private static string? RegionOfRole(RoleView role, Func<string, string?> regionOf)
    {
        if (RoleQuery.IsRemote(role)) return UkRegions.Remote;
        if (role.Cluster.Locations.Count is 0 or > 2) return null;
        return role.Cluster.Locations.Select(regionOf).Distinct().ToList() is [{ } only] ? only : null;
    }

    /// <summary>Advertised salaries by category, most roles first; a category below the minimum keeps its row, without figures.</summary>
    public static IReadOnlyList<SalaryBucket> PayByCategory(IReadOnlyList<RoleView> roles) =>
        Buckets(roles, CategoryName).OrderByDescending(b => b.Roles).ToList();

    /// <summary>Advertised day rates by category, only for categories with <see cref="Pay.MinimumSample"/> day-rate roles.</summary>
    public static IReadOnlyList<SalaryBucket> DayRatesByCategory(IReadOnlyList<RoleView> roles) =>
        Buckets(roles, CategoryName, DayRateMidpoint, Pay.DayRateRounding)
            .Where(b => b.Median is not null).OrderByDescending(b => b.Roles).ToList();

    private static string? CategoryName(RoleView r) => Categories.Find(r.Cluster.Category)?.Name;

    private static decimal? DayRateMidpoint(RoleView r) => r.Cluster.Pay?.MidpointFor(PayPeriod.Day);

    /// <summary>Advertised pay of roles that state how they are worked, in remote, hybrid, office order.</summary>
    public static IReadOnlyList<SalaryBucket> SalaryByWorkMode(IReadOnlyList<RoleView> roles) =>
        Buckets(roles, r => r.Cluster.Arrangement.Mode == WorkMode.Unknown ? null : r.Cluster.Arrangement.ModeText.Split(',')[0])
            .OrderBy(b => b.Label switch { "Remote" => 0, "Hybrid" => 1, _ => 2 }).ToList();

    /// <summary>
    /// One row per category with live roles, biggest first. One advertiser's copies of a job in other towns count once
    /// (<see cref="AdvertCopies"/>, round 3, PR 03): Noir's 76 ".NET Developer" adverts were half the .NET count.
    /// </summary>
    public static IReadOnlyList<CategorySummary> ByCategory(IReadOnlyList<RoleView> roles) =>
        Categories.All
            .Select(c => (Category: c, Roles: AdvertCopies.Collapse(roles.Where(r => r.Cluster.Category == c.Key).ToList()).Select(e => e.Lead).ToList()))
            .Where(x => x.Roles.Count > 0)
            .Select(x => new CategorySummary(x.Category, x.Roles.Count,
                Share(x.Roles, r => r.Cluster.DisclosedSalary is null),
                Share(x.Roles, r => r.VisaSponsor)))
            .OrderByDescending(c => c.Roles)
            .ToList();

    /// <summary>One row per label: the roles' midpoints (annual salaries unless another is given), counted once per role.</summary>
    private static IEnumerable<SalaryBucket> Buckets(IReadOnlyList<RoleView> roles, Func<RoleView, string?> label,
        Func<RoleView, decimal?>? midpoint = null, decimal roundTo = Pay.SalaryRounding) =>
        roles.Select(r => (Mid: (midpoint ?? RoleMidpoint)(r), Role: r))
            .Where(x => x.Mid is not null)
            .Select(x => (Label: label(x.Role), x.Mid))
            .Where(x => x.Label is not null)
            .GroupBy(x => x.Label!, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, Count: g.Count(), Figures: Pay.Quartiles(g.Select(x => x.Mid!.Value), roundTo)))
            .Select(g => new SalaryBucket(g.Key, g.Count, g.Figures?.P25, g.Figures?.Median, g.Figures?.P75));

    /// <summary>Share of the roles matching a condition; 0 when there are none.</summary>
    public static double Share(IReadOnlyCollection<RoleView> roles, Func<RoleView, bool> condition) =>
        roles.Count == 0 ? 0 : (double)roles.Count(condition) / roles.Count;
}
