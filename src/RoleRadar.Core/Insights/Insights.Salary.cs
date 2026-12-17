namespace RoleRadar.Core;

public sealed record SalaryBucket(string Label, int Roles, decimal P25, decimal Median, decimal P75);

public sealed record MonthlySalary(DateOnly Month, int Roles, decimal Median);

/// <summary>Live roles in one category, with its median pay and the shares hiding pay or from visa sponsors.</summary>
public sealed record CategorySummary(JobCategory Category, int Roles, decimal? MedianSalary, double HiddenSalaryShare, double SponsoredShare);

/// <summary>Advertised pay: per role, and summarised by level, place, working pattern, month and category.</summary>
public static partial class Insights
{
    /// <summary>Advertised annual salary per role (midpoint), skipping day rates. One value per role.</summary>
    public static decimal? RoleMidpoint(RoleView r) =>
        r.Cluster.Pay is { Period: PayPeriod.Year } pay ? Pay.Midpoint((pay.Min, pay.Max)) : null;

    /// <summary>
    /// The pay to compare a role on: its advertised salary, or the estimate when no advert states one.
    /// Null for day rates and for roles with neither.
    /// </summary>
    public static decimal? ComparablePay(RoleView r) =>
        RoleMidpoint(r) ?? (r.Cluster.DisclosedSalary is null ? r.EstimatedSalary?.Median : null);

    /// <summary>Median advertised annual salary across roles that state one; null when none do.</summary>
    public static decimal? MedianSalary(IReadOnlyList<RoleView> roles) =>
        Pay.Median(roles.Select(RoleMidpoint).OfType<decimal>()) is { } median ? Pay.Round(median) : null;

    public static IReadOnlyList<SalaryBucket> SalaryBySeniority(IReadOnlyList<RoleView> roles) =>
        Buckets(roles, r => r.Cluster.Seniority == Seniority.Unknown ? null : r.Cluster.Seniority.ToString(), 1)
            .OrderBy(b => Enum.Parse<Seniority>(b.Label)).ToList();

    /// <summary>Pay by town for towns with at least <paramref name="minRoles"/> salaried roles. Remote is its own place.</summary>
    public static IReadOnlyList<SalaryBucket> SalaryByPlace(IReadOnlyList<RoleView> roles, int minRoles = 3) =>
        Buckets(roles, r => r.Cluster.Locations.Count > 2 ? null : r.Cluster.Locations.FirstOrDefault(), minRoles)
            .OrderByDescending(b => b.Roles).ThenByDescending(b => b.Median).ToList();

    /// <summary>Advertised pay of roles that state how they are worked, in remote, hybrid, office order.</summary>
    public static IReadOnlyList<SalaryBucket> SalaryByWorkMode(IReadOnlyList<RoleView> roles, int minRoles = 3) =>
        Buckets(roles, r => r.Cluster.Arrangement.Mode == WorkMode.Unknown ? null : r.Cluster.Arrangement.ModeText.Split(',')[0], minRoles)
            .OrderBy(b => b.Label switch { "Remote" => 0, "Hybrid" => 1, _ => 2 }).ToList();

    public static IReadOnlyList<MonthlySalary> SalaryByMonth(IReadOnlyList<RoleView> roles) =>
        roles.Select(r => (Month: new DateOnly(r.Cluster.FirstAdvertisedAt.Year, r.Cluster.FirstAdvertisedAt.Month, 1), Mid: RoleMidpoint(r)))
            .Where(x => x.Mid is not null)
            .GroupBy(x => x.Month)
            .OrderBy(g => g.Key)
            .Select(g => new MonthlySalary(g.Key, g.Count(), Pay.Round(Pay.Median(g.Select(x => x.Mid!.Value))!.Value)))
            .ToList();

    /// <summary>One row per category with live roles, biggest first.</summary>
    public static IReadOnlyList<CategorySummary> ByCategory(IReadOnlyList<RoleView> roles) =>
        Categories.All
            .Select(c => (Category: c, Roles: roles.Where(r => r.Cluster.Category == c.Key).ToList()))
            .Where(x => x.Roles.Count > 0)
            .Select(x => new CategorySummary(x.Category, x.Roles.Count, MedianSalary(x.Roles),
                Share(x.Roles, r => r.Cluster.DisclosedSalary is null),
                Share(x.Roles, r => r.VisaSponsor)))
            .OrderByDescending(c => c.Roles)
            .ToList();

    private static IEnumerable<SalaryBucket> Buckets(IReadOnlyList<RoleView> roles, Func<RoleView, string?> label, int minRoles) =>
        roles.Select(r => (Label: label(r), Mid: RoleMidpoint(r)))
            .Where(x => x.Label is not null && x.Mid is not null)
            .GroupBy(x => x.Label!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() >= minRoles)
            .Select(g =>
            {
                var sorted = g.Select(x => x.Mid!.Value).Order().ToList();
                return new SalaryBucket(g.Key, sorted.Count,
                    Pay.Round(Pay.Percentile(sorted, 0.25)),
                    Pay.Round(Pay.Percentile(sorted, 0.5)),
                    Pay.Round(Pay.Percentile(sorted, 0.75)));
            });

    /// <summary>Share of the roles matching a condition; 0 when there are none.</summary>
    public static double Share(IReadOnlyCollection<RoleView> roles, Func<RoleView, bool> condition) =>
        roles.Count == 0 ? 0 : (double)roles.Count(condition) / roles.Count;
}
