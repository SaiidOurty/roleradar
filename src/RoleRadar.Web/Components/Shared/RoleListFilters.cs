using RoleRadar.Core;

namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// The roles page's search filters as its controls hold them, and the <see cref="RoleQuery"/> they make. Read from a link
/// with <see cref="FromLink"/>; the page writes <see cref="ToQuery"/> back to its URL, so a refresh or a copied link shows
/// the same roles. The page's own settings (live only, sort, hide applied) aren't part of a search and stay out.
/// </summary>
public sealed class RoleListFilters
{
    public string Query { get; set; } = "";
    /// <summary>A <see cref="Core.Verdict"/> name, or "" for all.</summary>
    public string Verdict { get; set; } = "";
    /// <summary>A <see cref="WorkMode"/> name, or "" for any.</summary>
    public string Mode { get; set; } = "";
    /// <summary>"permanent", "contract", "outside" (contract outside IR35), or "" for either.</summary>
    public string Terms { get; set; } = "";
    public bool SponsorsOnly { get; set; }
    public bool HideTrainingSchemes { get; set; }

    /// <summary>Leave out roles needing security clearance or police vetting (SC, DV, NPPV).</summary>
    public bool HideClearance { get; set; }

    /// <summary>Leave out roles open to sole UK nationals only.</summary>
    public bool HideUkNationalsOnly { get; set; }
    public int Radius { get; set; } = RoleQuery.DefaultRadius;
    public bool IncludeRemote { get; set; } = true;
    public bool IncludeUnlocated { get; set; }
    /// <summary>The skills ticked under "Skills I have" (#162), by their vocabulary names.</summary>
    public HashSet<string> Skills { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>With skills ticked, keep roles whose essential skills aren't known (round 4, PR 04).</summary>
    public bool IncludeUnknownSkills { get; set; }

    /// <summary>
    /// The filters a link sets, and the parameters left out: bad values, and ones the page has no control for
    /// (<c>minScore</c>, <c>ir35=inside</c>). <c>near</c> isn't named: the place box reads it and says what went wrong.
    /// </summary>
    public static (RoleListFilters Filters, IReadOnlyList<string> Ignored) FromLink(RoleQueryLink.Reading link)
    {
        var q = link.Query;
        var ignored = link.Problems.Select(p => p.Parameter).Where(p => p != "near").ToList();
        if (q.MinScore is not null) ignored.Add("minScore");
        if (q.Ir35 == Ir35.Inside || (q.Ir35 == Ir35.Outside && q.Contract == false)) ignored.Add("ir35");

        var filters = new RoleListFilters
        {
            Query = q.Q?.Trim() ?? "",
            Verdict = q.Verdict?.ToString() ?? "",
            Mode = q.Mode?.ToString() ?? "",
            Terms = (q.Contract, q.Ir35) switch
            {
                (false, _) => "permanent",
                (_, Ir35.Outside) => "outside",
                (true, _) => "contract",
                _ => "",
            },
            SponsorsOnly = q.VisaSponsor,
            HideTrainingSchemes = !q.IncludeTrainingSchemes,
            HideClearance = !q.IncludeClearance,
            HideUkNationalsOnly = !q.IncludeUkNationalsOnly,
            Radius = q.RadiusMiles,
            IncludeRemote = q.IncludeRemote,
            IncludeUnlocated = q.IncludeUnlocated,
            Skills = new(q.Skills?.Names ?? [], StringComparer.OrdinalIgnoreCase),
            IncludeUnknownSkills = q.IncludeUnknownSkills,
        };
        return (filters, ignored);
    }

    /// <summary>The search these filters make, the same one the API and RSS feed run.</summary>
    public RoleQuery ToQuery(string? category, VisitorLocation? near) => new(
        Q: string.IsNullOrWhiteSpace(Query) ? null : Query,
        Category: category,
        VisaSponsor: SponsorsOnly,
        Mode: Enum.TryParse<WorkMode>(Mode, out var mode) ? mode : null,
        Contract: Terms switch { "permanent" => false, "contract" or "outside" => true, _ => null },
        Ir35: Terms == "outside" ? Ir35.Outside : null,
        Verdict: Enum.TryParse<Core.Verdict>(Verdict, out var verdict) ? verdict : null,
        Near: near, Radius: Radius, IncludeRemote: IncludeRemote, IncludeUnlocated: IncludeUnlocated,
        Skills: Skills.Count > 0 ? SkillSet.Of(Skills) : null,
        IncludeTrainingSchemes: !HideTrainingSchemes, IncludeClearance: !HideClearance, IncludeUkNationalsOnly: !HideUkNationalsOnly,
        IncludeUnknownSkills: IncludeUnknownSkills && Skills.Count > 0);
}
