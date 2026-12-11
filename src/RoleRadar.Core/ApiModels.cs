namespace RoleRadar.Core;

/// <summary>Salary shown for a role: the advertised range, or an estimate from similar roles.</summary>
public sealed record SalaryBand(decimal Min, decimal Max, bool Estimated);

/// <summary>One de-duplicated role as returned by the public API and feeds.</summary>
public sealed record RoleSummary(
    string Id,
    string Title,
    string Category,
    IReadOnlyList<string> Stack,
    string CategoryReason,
    string Location,
    IReadOnlyList<string> Locations,
    string Seniority,
    int Adverts,
    IReadOnlyList<string> Posters,
    int Agencies,
    int Reposts,
    SalaryBand? Salary,
    DateTimeOffset FirstSeen,
    DateTimeOffset LastSeen,
    int Score,
    string Verdict,
    IReadOnlyList<string> Flags,
    bool VisaSponsor,
    string WorkMode,
    int? OfficeDays,
    bool Contract,
    string Ir35)
{
    public static RoleSummary From(RoleView r)
    {
        var c = r.Cluster;
        var salary = c.DisclosedSalary is { } d ? new SalaryBand(d.Min, d.Max, false)
            : r.EstimatedSalary is { } e ? new SalaryBand(e.P25, e.P75, true)
            : null;
        return new(c.Key, c.Title, c.Category, r.Stack ?? [], CategoryClassifier.Match(c.Representative)?.Reason.ToString() ?? "", c.Location, c.Locations, c.Seniority.ToString(), c.Listings.Count,
            c.Posters, c.AgencyPosterCount, c.RepostCount, salary, c.FirstAdvertisedAt, c.LastSeenAt,
            r.Signal.Score, r.Signal.Verdict.ToString(), r.Signal.Flags.Select(f => f.Code).ToList(), r.VisaSponsor,
            c.Arrangement.Mode.ToString(), c.Arrangement.OfficeDays, c.Arrangement.Contract, c.Arrangement.Ir35.ToString());
    }
}

/// <summary>Filters shared by the API and the RSS feed.</summary>
/// <param name="Category">A category key; null for every category.</param>
/// <param name="VisaSponsor">Only roles advertised by an employer licensed to sponsor Skilled Worker visas.</param>
/// <param name="Mode">Only roles worked this way.</param>
/// <param name="Contract">True for contract roles only, false for permanent or unstated only.</param>
/// <param name="Ir35">Only contracts with this stated IR35 status.</param>
public sealed record RoleQuery(int? MinScore = null, string? Q = null, string? Category = null, bool VisaSponsor = false,
    WorkMode? Mode = null, bool? Contract = null, Ir35? Ir35 = null)
{
    public IEnumerable<RoleView> Apply(IEnumerable<RoleView> roles) =>
        roles.Where(r => r.Signal.Score >= (MinScore ?? 0))
             .Where(r => Category is null || r.Cluster.Category == Category)
             .Where(r => !VisaSponsor || r.VisaSponsor)
             .Where(r => Mode is null || r.Cluster.Arrangement.Mode == Mode)
             .Where(r => Contract is null || r.Cluster.Arrangement.Contract == Contract)
             .Where(r => Ir35 is null || r.Cluster.Arrangement.Ir35 == Ir35)
             .Where(r => string.IsNullOrWhiteSpace(Q) || r.Cluster.Title.Contains(Q.Trim(), StringComparison.OrdinalIgnoreCase));
}
