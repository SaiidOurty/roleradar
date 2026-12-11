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
    string? SponsorshipWording,
    string? VisaPay,
    int? Applications,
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
            r.Visa?.Wording.ToString(), r.Visa?.Pay.ToString(), c.Applications?.Total,
            c.Arrangement.Mode.ToString(), c.Arrangement.OfficeDays, c.Arrangement.Contract, c.Arrangement.Ir35.ToString());
    }
}

/// <summary>
/// The role filters, shared by the role list, the API and the RSS feed so all three return the same roles
/// for the same search. <see cref="ToQueryString"/> writes them back as URL parameters the API and feed accept.
/// </summary>
/// <param name="Q">A title search: matches the phrase, or every word of it in any order ("react senior" finds "Senior React Developer").</param>
/// <param name="Category">A category key; null for every category.</param>
/// <param name="VisaSponsor">Only roles advertised by an employer licensed to sponsor Skilled Worker visas.</param>
/// <param name="Mode">Only roles worked this way.</param>
/// <param name="Contract">True for contract roles only, false for permanent or unstated only.</param>
/// <param name="Ir35">Only contracts with this stated IR35 status.</param>
/// <param name="Verdict">Only roles with this verdict.</param>
public sealed record RoleQuery(int? MinScore = null, string? Q = null, string? Category = null, bool VisaSponsor = false,
    WorkMode? Mode = null, bool? Contract = null, Ir35? Ir35 = null, Verdict? Verdict = null)
{
    /// <summary>Longer searches are cut to this: no job title needs more, and it bounds the work per request.</summary>
    public const int MaxQueryLength = 100;

    private string? Search => string.IsNullOrWhiteSpace(Q) ? null : (Q.Trim() is { Length: > MaxQueryLength } cut ? cut[..MaxQueryLength] : Q.Trim());

    public IEnumerable<RoleView> Apply(IEnumerable<RoleView> roles)
    {
        var search = Search;
        var tokens = search is null ? null : Text.TitleTokens(search);
        return roles.Where(r => r.Signal.Score >= (MinScore ?? 0))
             .Where(r => Category is null || r.Cluster.Category == Category)
             .Where(r => !VisaSponsor || r.VisaSponsor)
             .Where(r => Mode is null || r.Cluster.Arrangement.Mode == Mode)
             .Where(r => Contract is null || r.Cluster.Arrangement.Contract == Contract)
             .Where(r => Ir35 is null || r.Cluster.Arrangement.Ir35 == Ir35)
             .Where(r => Verdict is null || r.Signal.Verdict == Verdict)
             .Where(r => search is null ||
                         r.Cluster.Title.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                         (tokens!.Count > 0 && tokens.All(r.Cluster.TitleTokens.Contains)));
    }

    /// <summary>These filters as URL parameters (without the "?"), in the form /api/roles and /feed.xml read.</summary>
    public string ToQueryString()
    {
        var parts = new List<string>();
        if (Category is not null) parts.Add($"category={Category}");
        if (Search is { } q) parts.Add($"q={Uri.EscapeDataString(q)}");
        if (MinScore is > 0) parts.Add($"minScore={MinScore}");
        if (VisaSponsor) parts.Add("sponsor=true");
        if (Mode is { } m && m != WorkMode.Unknown) parts.Add($"mode={m.ToString().ToLowerInvariant()}");
        if (Contract is { } c) parts.Add($"contract={(c ? "true" : "false")}");
        if (Ir35 is RoleRadar.Core.Ir35.Outside or RoleRadar.Core.Ir35.Inside) parts.Add($"ir35={Ir35.ToString()!.ToLowerInvariant()}");
        if (Verdict is { } v) parts.Add($"verdict={v.ToString().ToLowerInvariant()}");
        return string.Join('&', parts);
    }
}
