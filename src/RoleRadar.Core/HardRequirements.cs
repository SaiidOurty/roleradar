using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>Something an advert says the person must have or accept, which many people can't offer.</summary>
public enum HardRequirement
{
    ScClearance,
    DvClearance,
    Nppv,
    Bpss,
    UkNationalOnly,
    DrivingLicence,
    ShiftWork,
    OnCall,
}

/// <summary>
/// Hard requirements read from an advert (fix prompt round 2, PR 3): security clearance (SC, DV, NPPV police vetting,
/// BPSS checks), "sole UK nationals only", a required driving licence, shift work and on-call duty. Read from the full
/// advert when its details are fetched (a reader of <see cref="AdvertText"/>, so only codes are kept) and from the
/// title and search snippet, so "SC Cleared" in a title counts before the advert has been read. A role has a
/// requirement when any of its adverts states it. IR35 status isn't here: <see cref="WorkArrangement"/> reads it.
/// </summary>
public static partial class HardRequirements
{
    public const string Prefix = "req.";

    private static readonly (HardRequirement Requirement, string Code, Regex Pattern)[] Rules =
    [
        (HardRequirement.DvClearance, "dv", Dv()),
        (HardRequirement.ScClearance, "sc", Sc()),
        (HardRequirement.Nppv, "nppv", Nppv()),
        (HardRequirement.Bpss, "bpss", Bpss()),
        (HardRequirement.UkNationalOnly, "uk-national", UkNational()),
        (HardRequirement.DrivingLicence, "driving", Driving()),
        (HardRequirement.ShiftWork, "shifts", Shifts()),
        (HardRequirement.OnCall, "on-call", OnCall()),
    ];

    /// <summary>Clearance that the "hide roles needing clearance" filter leaves out. A BPSS check is a basic one most people pass.</summary>
    public static readonly IReadOnlySet<HardRequirement> Clearance =
        new HashSet<HardRequirement> { HardRequirement.ScClearance, HardRequirement.DvClearance, HardRequirement.Nppv };

    /// <summary>The codes a text gives, for <see cref="AdvertText"/>.</summary>
    public static IEnumerable<string> Codes(string text) => In(text).Select(r => Prefix + Rules.First(x => x.Requirement == r).Code);

    /// <summary>The requirements a text states, in a fixed order.</summary>
    public static IReadOnlyList<HardRequirement> In(string? text)
    {
        // Sentence by sentence, skipping hedged ones: employer boilerplate such as "vetting may apply, this could
        // include SC" or "some posts are restricted to sole UK nationals" isn't this job's requirement.
        var sentences = Sentence().Split((text ?? "").ToLowerInvariant().Replace('’', '\''))
            .Where(s => !Hedged().IsMatch(s)).ToList();
        return Rules.Where(r => sentences.Any(s => r.Pattern.IsMatch(s))).Select(r => r.Requirement).ToList();
    }

    [GeneratedRegex(@"(?<=[.!?;])\s+|\n")]
    private static partial Regex Sentence();

    [GeneratedRegex(@"\b(may|might|could) (apply|include|be (required|needed|asked|restricted))\b|\bsome (posts|roles|positions|vacancies) (are|may|will)\b|\bif (required|needed|applicable)\b|\b(isn'?t|is not|not|aren'?t|are not) (needed|required|essential|necessary)\b|\bwould be (useful|beneficial|desirable|advantageous|an advantage|a bonus|a plus|nice)\b|\b(desirable|nice to have|preferred|a plus|advantageous)\b")]
    private static partial Regex Hedged();

    /// <summary>One advert's requirements: its title and snippet, and its full text's codes once it has been read.</summary>
    public static IReadOnlyList<HardRequirement> Of(JobListing listing) =>
        In($"{listing.Title} . {listing.Description}")
            .Concat(AdvertText.Codes(listing.TextSignals).Where(c => c.StartsWith(Prefix, StringComparison.Ordinal))
                .Select(c => Rules.FirstOrDefault(r => Prefix + r.Code == c)).Where(r => r.Pattern is not null).Select(r => r.Requirement))
            .Distinct().Order().ToList();

    /// <summary>A role's requirements: any one of its adverts stating it is enough.</summary>
    public static IReadOnlyList<HardRequirement> For(RoleCluster role) =>
        role.Listings.SelectMany(Of).Distinct().Order().ToList();

    /// <summary>Whether the role needs security clearance or police vetting (not just a BPSS check).</summary>
    public static bool NeedsClearance(RoleCluster role) => role.Requirements.Any(Clearance.Contains);

    /// <summary>Whether the role is open to sole UK nationals only.</summary>
    public static bool UkNationalsOnly(RoleCluster role) => role.Requirements.Contains(HardRequirement.UkNationalOnly);

    /// <summary>The badge: "SC clearance", "Sole UK nationals only".</summary>
    public static string Label(HardRequirement requirement) => requirement switch
    {
        HardRequirement.ScClearance => "SC clearance",
        HardRequirement.DvClearance => "DV clearance",
        HardRequirement.Nppv => "Police vetting (NPPV)",
        HardRequirement.Bpss => "BPSS check",
        HardRequirement.UkNationalOnly => "Sole UK nationals only",
        HardRequirement.DrivingLicence => "Driving licence",
        HardRequirement.ShiftWork => "Shift work",
        _ => "On-call",
    };

    /// <summary>What the badge means, for its tooltip and the role page.</summary>
    public static string Explanation(HardRequirement requirement) => requirement switch
    {
        HardRequirement.ScClearance => "An advert asks for Security Check (SC) clearance, or eligibility for it, which usually needs about five years living in the UK.",
        HardRequirement.DvClearance => "An advert asks for Developed Vetting (DV), the highest UK clearance, which usually needs about ten years living in the UK.",
        HardRequirement.Nppv => "An advert asks for Non Police Personnel Vetting (NPPV), the vetting police forces use for staff and contractors.",
        HardRequirement.Bpss => "An advert asks for a Baseline Personnel Security Standard (BPSS) check: identity, right to work and a basic criminal record check.",
        HardRequirement.UkNationalOnly => "An advert says only sole UK nationals can be considered, so dual nationals and others can't apply.",
        HardRequirement.DrivingLicence => "An advert says you must hold a driving licence.",
        HardRequirement.ShiftWork => "An advert mentions shift work, such as rotating, night or 24/7 shifts.",
        _ => "An advert mentions an on-call rota or out-of-hours support.",
    };

    [GeneratedRegex(@"\b(e?dv)[ -]?(clearance|cleared|clearable|eligible|level|vetting|vetted)\b|\bdeveloped vetting\b|\b(active|current|live|valid|hold|holding) (e?dv)\b")]
    private static partial Regex Dv();

    [GeneratedRegex(@"\bsc[ -]?(clearance|cleared|clearable|eligible|eligibility|level|vetting|vetted)\b|\bsecurity check \(sc\)|\b(active|current|live|valid|hold|holding|obtain|achieve) sc\b|\bsc security clearance\b|\bsc ?/ ?e?dv\b")]
    private static partial Regex Sc();

    [GeneratedRegex(@"\bnppv ?[1-3]?\b|\bnon[ -]police personnel vetting\b")]
    private static partial Regex Nppv();

    [GeneratedRegex(@"\bbpss\b|\bbaseline personnel security standard\b")]
    private static partial Regex Bpss();

    [GeneratedRegex(@"\bsole (uk|british) nationals?\b|\b(uk|british) nationals? only\b|\bonly (consider |accept )?(sole )?(uk|british) nationals?\b|\bmust be (a )?(sole )?(uk|british) (national|citizen)\b|\bbritish citizens? only\b|\bdual nationals? (cannot|can not|can't|will not|won't)\b")]
    private static partial Regex UkNational();

    [GeneratedRegex(@"\b(must|required|essential|need|needs|you('ll| will) need|hold|holder of)\b[^.\n]{0,40}\bdriving licen[cs]e\b|\bdriving licen[cs]e\b[^.\n]{0,30}\b(required|essential|is a must|needed|mandatory)\b")]
    private static partial Regex Driving();

    [GeneratedRegex(@"\bshift (work|working|pattern|patterns|rota|rotas|allowance|basis)\b|\b(rotating|rotational|night|nights|24/7|24x7|continental|day and night) shifts?\b|\bwork(ing)? (on )?shifts\b|\bshifts? (basis|pattern)\b")]
    private static partial Regex Shifts();

    [GeneratedRegex(@"\bon[ -]call (rota|rotas|duties|duty|support|basis|allowance|cover|schedule|responsibilities)\b|\b(participate|take part|part) in (an |the )?on[ -]call\b|\bout[ -]of[ -]hours (support|on[ -]call|cover)\b")]
    private static partial Regex OnCall();
}
