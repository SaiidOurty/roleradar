namespace RoleRadar.Core;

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
/// <param name="Near">
/// Only roles within <see cref="RadiusMiles"/> of here, in a straight line to the nearest of a role's located places.
/// Remote roles are kept whatever the distance (unless <paramref name="IncludeRemote"/> is false); roles with no
/// located place are left out (unless <paramref name="IncludeUnlocated"/>), and <see cref="UnlocatedLeftOut"/> counts them.
/// Roles one advertiser lists in many places (<see cref="RoleView.Spread"/>) are always left out: they are near everyone.
/// </param>
/// <param name="IncludeTrainingSchemes">False to leave out paid-training schemes (<see cref="RoleView.TrainingScheme"/>).</param>
/// <param name="AnyWord">
/// True to match titles with any of the searched words rather than all of them: only the fallback
/// <see cref="ApplyOrSomeWords"/> sets it, when no title has them all. Never in a link.
/// </param>
/// <param name="IncludeClearance">False to leave out roles needing security clearance or police vetting (<see cref="HardRequirements.NeedsClearance"/>).</param>
/// <param name="IncludeUkNationalsOnly">False to leave out roles open to sole UK nationals only (<see cref="HardRequirements.UkNationalsOnly"/>).</param>
/// <param name="Radius">Miles from <paramref name="Near"/>: one of <see cref="RadiusOptions"/>; null for <see cref="DefaultRadius"/>.</param>
/// <param name="Skills">
/// The skills someone has (#162): roles whose adverts call another skill essential are left out. Null or empty for no
/// skills filter.
/// </param>
/// <param name="IncludeUnknownSkills">
/// With <paramref name="Skills"/>, true to keep roles whose essential skills aren't known (their adverts haven't been read
/// for skills, or name none). Left out by default (round 4, PR 04): they passed every skills filter, so ticking C# showed
/// 322 roles when 18 asked for it. <see cref="UnknownSkillsLeftOut"/> counts them.
/// </param>
public sealed record RoleQuery(int? MinScore = null, string? Q = null, string? Category = null, bool VisaSponsor = false,
    WorkMode? Mode = null, bool? Contract = null, Ir35? Ir35 = null, Verdict? Verdict = null,
    VisitorLocation? Near = null, int? Radius = null, bool IncludeRemote = true, bool IncludeUnlocated = false, SkillSet? Skills = null,
    bool IncludeTrainingSchemes = true, bool IncludeClearance = true, bool IncludeUkNationalsOnly = true, bool AnyWord = false,
    bool IncludeUnknownSkills = false)
{
    public static readonly IReadOnlyList<int> RadiusOptions = [5, 10, 25, 50, 100];
    public const int DefaultRadius = 25;

    public int RadiusMiles => Radius ?? DefaultRadius;

    /// <summary>Longer searches are cut to this: no job title needs more, and it bounds the work per request.</summary>
    public const int MaxQueryLength = 100;

    private string? Search => string.IsNullOrWhiteSpace(Q) ? null : (Q.Trim() is { Length: > MaxQueryLength } cut ? cut[..MaxQueryLength] : Q.Trim());

    /// <summary>
    /// The roles these filters keep. <paramref name="pointOf"/> locates a role's place names
    /// (<see cref="MarketSnapshot.PointOf"/>); it's needed only when <see cref="Near"/> is set.
    /// </summary>
    public IEnumerable<RoleView> Apply(IEnumerable<RoleView> roles, Func<string, GeoPoint?>? pointOf = null)
    {
        if (Near is not null && pointOf is null) throw new ArgumentNullException(nameof(pointOf), "A distance filter needs the places' locations.");
        var search = Search;
        var words = TitleSearch.Words(search);
        return roles.Where(r => r.Signal.Score >= (MinScore ?? 0))
             .Where(r => Category is null || r.Cluster.Category == Category)
             .Where(r => !VisaSponsor || r.VisaSponsor)
             .Where(r => Mode is null || r.Cluster.Arrangement.Mode == Mode)
             .Where(r => Contract is null || r.Cluster.Arrangement.Contract == Contract)
             .Where(r => Ir35 is null || r.Cluster.Arrangement.Ir35 == Ir35)
             .Where(r => Verdict is null || r.Signal.Verdict == Verdict)
             .Where(r => Skills is not { Count: > 0 } had || HasSkillsFor(r, had))
             .Where(r => IncludeTrainingSchemes || !r.TrainingScheme)
             .Where(r => IncludeClearance || !HardRequirements.NeedsClearance(r.Cluster))
             .Where(r => IncludeUkNationalsOnly || !HardRequirements.UkNationalsOnly(r.Cluster))
             .Where(r => search is null || r.Cluster.Title.Contains(search, StringComparison.OrdinalIgnoreCase) || TitleSearch.Matches(r.Cluster.Title, words, AnyWord))
             .Where(r => Near is null || IsNear(r, pointOf!));
    }

    /// <summary>
    /// The roles with every searched word in the title; when none has them all, those with some of them, and
    /// <c>SomeWords</c> says so (round 3, PR 09): "No roles have all these words; showing roles with some of them".
    /// </summary>
    public (IReadOnlyList<RoleView> Roles, bool SomeWords) ApplyOrSomeWords(IEnumerable<RoleView> roles, Func<string, GeoPoint?>? pointOf = null)
    {
        var all = roles as IReadOnlyCollection<RoleView> ?? roles.ToList();
        var found = Apply(all, pointOf).ToList();
        if (found.Count > 0 || TitleSearch.Words(Search).Count < 2) return (found, false);
        var some = (this with { AnyWord = true }).Apply(all, pointOf).ToList();
        return (some, some.Count > 0);
    }

    /// <summary>Titles with the search as one phrase first, each group keeping the order it came in.</summary>
    public IEnumerable<RoleView> PhraseFirst(IEnumerable<RoleView> roles) =>
        Search is not { } search ? roles : roles.OrderByDescending(r => TitleSearch.HasPhrase(r.Cluster.Title, search));

    /// <summary>
    /// How far the role is from <see cref="Near"/>; null with no location set, for a remote role (it shows "Remote"
    /// instead), when none of its places is located, or when one advertiser lists it in many places
    /// (<see cref="RoleView.Spread"/>): such a role is near everyone.
    /// </summary>
    public RoleDistance? DistanceTo(RoleView role, Func<string, GeoPoint?> pointOf) =>
        Near is null || IsRemote(role) || role.Spread is not null ? null : RoleDistance.Nearest(role.Cluster, Near.Point, pointOf);

    /// <summary>Roles that match every other filter but were left out because their essential skills aren't known.</summary>
    public int UnknownSkillsLeftOut(IEnumerable<RoleView> roles, Func<string, GeoPoint?>? pointOf = null) =>
        Skills is not { Count: > 0 } || IncludeUnknownSkills ? 0
            : (this with { IncludeUnknownSkills = true }).Apply(roles, pointOf).Count(r => SkillNeeds.For(r.Cluster).Essential.Count == 0);

    /// <summary>Every essential skill the role's adverts name is one they have; a role with none known only when asked for.</summary>
    private bool HasSkillsFor(RoleView role, SkillSet had) =>
        SkillNeeds.For(role.Cluster).Essential is { Count: > 0 } essential ? essential.All(had.Contains) : IncludeUnknownSkills;

    /// <summary>Roles that match every other filter but were left out because none of their places has a location.</summary>
    public int UnlocatedLeftOut(IEnumerable<RoleView> roles, Func<string, GeoPoint?> pointOf) =>
        Near is null || IncludeUnlocated ? 0
            : (this with { IncludeUnlocated = true }).Apply(roles, pointOf).Count(r => !IsRemote(r) && r.Spread is null && DistanceTo(r, pointOf) is null);

    /// <summary>Located roles nearest first, then remote roles, then any without a location; best signal first within each.</summary>
    public IEnumerable<RoleView> NearestFirst(IEnumerable<RoleView> roles, Func<string, GeoPoint?> pointOf) =>
        roles.Select(r => (Role: r, Distance: DistanceTo(r, pointOf)))
             .OrderBy(x => x.Distance is not null ? 0 : IsRemote(x.Role) ? 1 : 2)
             .ThenBy(x => x.Distance?.Miles ?? 0)
             .ThenByDescending(x => x.Role.Signal.Score)
             .Select(x => x.Role);

    public static bool IsRemote(RoleView role) => role.Cluster.Arrangement.Mode == WorkMode.Remote;

    private bool IsNear(RoleView role, Func<string, GeoPoint?> pointOf)
    {
        if (IsRemote(role)) return IncludeRemote;
        if (role.Spread is not null) return false;
        return DistanceTo(role, pointOf) is { } distance ? distance.Miles <= RadiusMiles : IncludeUnlocated;
    }

    /// <summary>
    /// These filters as URL parameters (without the "?"), in the form <see cref="RoleQueryLink.Read"/>, /api/roles and
    /// /feed.xml read.
    /// </summary>
    /// <param name="nearLabel">The place's label when it hasn't been looked up yet (<see cref="Near"/> is null), so a link
    /// keeps it and tries again.</param>
    public string ToQueryString(string? nearLabel = null) =>
        string.Join('&', ToParameters(nearLabel).Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value)}"));

    /// <summary>
    /// These filters as URL parameters, unescaped, in <see cref="RoleQueryLink.Names"/> order. The category is always
    /// stated (<c>all</c> for all of UK tech, #100), so a link means the same everywhere; other filters not set are left out.
    /// </summary>
    /// <param name="nearLabel">As for <see cref="ToQueryString"/>.</param>
    public IReadOnlyList<(string Name, string Value)> ToParameters(string? nearLabel = null)
    {
        var parts = new List<(string, string)>();
        parts.Add(("category", Category ?? Categories.AllKey));
        if (Search is { } q) parts.Add(("q", q));
        if (MinScore is > 0) parts.Add(("minScore", MinScore.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        if (VisaSponsor) parts.Add(("sponsor", "true"));
        if (Mode is { } m && m != WorkMode.Unknown) parts.Add(("mode", m.ToString().ToLowerInvariant()));
        if (Contract is { } c) parts.Add(("contract", c ? "true" : "false"));
        if (Ir35 is RoleRadar.Core.Ir35.Outside or RoleRadar.Core.Ir35.Inside) parts.Add(("ir35", Ir35.ToString()!.ToLowerInvariant()));
        if (Verdict is { } v) parts.Add(("verdict", v.ToString().ToLowerInvariant()));
        if (Skills is { Count: > 0 } had)
        {
            parts.Add(("skills", had.ToString()));
            if (IncludeUnknownSkills) parts.Add((RoleQueryLink.UnknownSkills, "true"));
        }
        if (!IncludeTrainingSchemes) parts.Add(("training", "false"));
        // Round 3, PR 07: "hide" names that read the way the box does (the old clearance=false still opens).
        if (!IncludeClearance) parts.Add((RoleQueryLink.HideClearance, "1"));
        if (!IncludeUkNationalsOnly) parts.Add((RoleQueryLink.HideUkNationalsOnly, "1"));
        // Only the label: never a full postcode, which is never kept (see VisitorPlaceInput).
        if ((Near?.Label ?? nearLabel?.Trim()) is { Length: > 0 } label)
        {
            parts.Add(("near", label));
            parts.Add(("radius", RadiusMiles.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            if (!IncludeRemote) parts.Add(("remote", "false"));
            if (IncludeUnlocated) parts.Add(("unlocated", "true"));
        }
        return parts;
    }
}
