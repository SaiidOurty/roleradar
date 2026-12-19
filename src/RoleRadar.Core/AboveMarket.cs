namespace RoleRadar.Core;

/// <summary>
/// A role whose advertised salary is above the 90th percentile of comparable live roles that advertise one (F5, #35):
/// "Above 9 in 10 senior roles in Data that advertise pay (42 roles)".
/// </summary>
/// <param name="Level">The level compared within; null when the comparison is the whole category.</param>
/// <param name="Category">The category's display name.</param>
/// <param name="Roles">How many other roles the comparison used.</param>
public sealed record AboveMarket(Seniority? Level, string Category, int Roles)
{
    public string Text =>
        $"Above 9 in 10 {(Level is { } level ? level.ToString().ToLowerInvariant() + " " : "")}roles in {Category} that advertise pay ({Roles} roles)";

    /// <summary>The percentile a role's midpoint must be above: the 90th, so the badge stays rare (the 75th marked 17% of salaried roles).</summary>
    public const double Percentile = 0.9;

    /// <summary>
    /// The roles, each with its <see cref="RoleView.AboveMarket"/> set when it is above market. Only a role advertising
    /// an annual salary with a stated period can be; a role with a scam warning never is. Its group is the live roles
    /// (<paramref name="isLive"/>) with an advertised, stated-period, plausible annual salary in the same category and level, or else the same
    /// category, never counting the role itself, and it needs <see cref="Pay.MinimumSample"/> roles. Roles one advertiser lists
    /// in many places (<see cref="RoleView.Spread"/>) are left out of every group, as they are of near-me and place figures.
    /// </summary>
    public static IReadOnlyList<RoleView> Mark(IReadOnlyList<RoleView> roles, Func<RoleView, bool> isLive)
    {
        var peers = roles.Where(r => isLive(r) && r.Spread is null)
            .Select(r => (Role: r, Mid: AdvertisedAnnualMidpoint(r)))
            .Where(x => x.Mid is not null)
            .Select(x => (x.Role.Cluster.Category, x.Role.Cluster.Seniority, Mid: x.Mid!.Value, x.Role.Cluster))
            .ToList();
        var byCategory = peers.ToLookup(p => p.Category);
        var byLevel = peers.Where(p => p.Seniority != Seniority.Unknown).ToLookup(p => (p.Category, p.Seniority));

        AboveMarket? For(RoleView role)
        {
            if (AdvertisedAnnualMidpoint(role) is not { } mid || role.Signal.Flags.Any(f => f.Code.StartsWith("scam.", StringComparison.Ordinal))) return null;

            var c = role.Cluster;
            var name = Categories.Find(c.Category)?.Name ?? c.Category;
            var level = c.Seniority == Seniority.Unknown ? [] : Others(byLevel[(c.Category, c.Seniority)]);
            if (level.Count >= Pay.MinimumSample) return Above(mid, level) ? new(c.Seniority, name, level.Count) : null;
            var category = Others(byCategory[c.Category]);
            return category.Count >= Pay.MinimumSample && Above(mid, category) ? new(null, name, category.Count) : null;

            List<decimal> Others(IEnumerable<(string, Seniority, decimal Mid, RoleCluster Cluster)> group) =>
                group.Where(p => !ReferenceEquals(p.Cluster, c)).Select(p => p.Mid).Order().ToList();
        }

        return roles.Select(r => For(r) is { } position ? r with { AboveMarket = position } : r).ToList();
    }

    /// <summary>
    /// The midpoint of an advertised annual salary with a stated period that's plausible; null for inferred periods, day
    /// and hourly rates, implausible figures and estimates. Both the role and its group must have one.
    /// </summary>
    private static decimal? AdvertisedAnnualMidpoint(RoleView r) =>
        SalaryFigure.Of(r) is { Basis: PayBasis.Advertised, Period: PayPeriod.Year } ? Insights.RoleMidpoint(r) : null;

    /// <summary>Above the <see cref="Percentile"/> (unrounded) of the sorted midpoints.</summary>
    private static bool Above(decimal midpoint, IReadOnlyList<decimal> sorted) => midpoint > Pay.Percentile(sorted, Percentile);
}
