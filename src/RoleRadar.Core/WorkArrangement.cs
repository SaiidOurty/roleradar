using System.Text.RegularExpressions;

namespace RoleRadar.Core;

public enum WorkMode { Unknown, Remote, Hybrid, Office }

public enum Ir35 { Unknown, Outside, Inside }

/// <summary>What decided whether an advert is a contract (#114), in the order the rules are tried.</summary>
public enum ContractEvidence
{
    /// <summary>Nothing says contract: no IR35 status, no board type, no contract wording, no day rate.</summary>
    None,
    /// <summary>The advert states an IR35 status: only contractors have one, whatever the board type says.</summary>
    Ir35,
    /// <summary>The board's job type is contract.</summary>
    BoardContract,
    /// <summary>The board's job type is permanent or temporary: not a contract, whatever the text says.</summary>
    BoardNotContract,
    /// <summary>No board type; the text says contract or freelance, and not permanent.</summary>
    Text,
    /// <summary>No board type or wording; the pay is a day rate. Hourly pay alone isn't evidence: PAYE and temporary roles pay by the hour.</summary>
    DayRate,
}

/// <summary>
/// Where and on what terms a role is worked, as its adverts state it.
/// </summary>
/// <param name="OfficeDays">Days a week in the office for a hybrid role, when the adverts say.</param>
/// <param name="Contract">A contract or freelance role (<see cref="WorkArrangements.Evidence"/>).</param>
/// <param name="Ir35">The contract's IR35 status, when stated: outside means the contractor is taxed as a business.</param>
public sealed record WorkArrangement(WorkMode Mode, int? OfficeDays, bool Contract, Ir35 Ir35)
{
    public static readonly WorkArrangement Unknown = new(WorkMode.Unknown, null, false, Ir35.Unknown);

    /// <summary>"Hybrid, 2 days in office", "Remote", "Office-based"; empty when not stated.</summary>
    public string ModeText => Mode switch
    {
        WorkMode.Remote => "Remote",
        WorkMode.Hybrid => OfficeDays is { } d ? $"Hybrid, {d} {(d == 1 ? "day" : "days")} in office" : "Hybrid",
        WorkMode.Office => "Office-based",
        _ => "",
    };

    /// <summary>"Contract, outside IR35", "Contract"; empty for permanent or unstated roles.</summary>
    public string ContractText => !Contract ? "" : Ir35 switch
    {
        Ir35.Outside => "Contract, outside IR35",
        Ir35.Inside => "Contract, inside IR35",
        _ => "Contract",
    };
}

/// <summary>
/// Reads remote, hybrid or office working, contract terms and IR35 status from an advert's title, location and
/// snippet. Only what an advert states is used: silence is <see cref="WorkMode.Unknown"/>, never a guess.
/// </summary>
public static partial class WorkArrangements
{
    public static WorkArrangement Read(JobListing listing)
    {
        var text = $"{listing.Title} . {listing.Location} . {listing.Description}".ToLowerInvariant();

        var days = OfficeDays(text);
        var mode =
            FullyRemote().IsMatch(text) ? WorkMode.Remote
            : FullWeekInOffice().IsMatch(text) ? WorkMode.Office
            : days is not null || Hybrid().IsMatch(text) ? WorkMode.Hybrid
            : Remote().IsMatch(text) && !NotRemote().IsMatch(text) ? WorkMode.Remote
            : Office().IsMatch(text) ? WorkMode.Office
            : WorkMode.Unknown;

        var ir35 = Ir35Undecided().IsMatch(text) ? Ir35.Unknown
            : OutsideIr35().IsMatch(text) ? Ir35.Outside : InsideIr35().IsMatch(text) ? Ir35.Inside : Ir35.Unknown;
        var contract = Evidence(listing, text) is not (ContractEvidence.None or ContractEvidence.BoardNotContract);

        return new(mode, mode == WorkMode.Hybrid ? days : null, contract, ir35);
    }

    /// <summary>
    /// What makes an advert a contract or not (#114): a stated IR35 status; else the board's own job type (Reed's
    /// "contract", "permanent", "temporary"); else contract wording that doesn't also say permanent; else a day rate.
    /// </summary>
    public static ContractEvidence Evidence(JobListing listing) =>
        Evidence(listing, $"{listing.Title} . {listing.Location} . {listing.Description}".ToLowerInvariant());

    private static ContractEvidence Evidence(JobListing listing, string text) =>
        OutsideIr35().IsMatch(text) || InsideIr35().IsMatch(text) ? ContractEvidence.Ir35
        : BoardSaysContract(listing.ContractType) is { } board ? (board ? ContractEvidence.BoardContract : ContractEvidence.BoardNotContract)
        : Contract().IsMatch(text) && !Permanent().IsMatch(text) ? ContractEvidence.Text
        : Pay.Of(listing) is { Period: PayPeriod.Day } ? ContractEvidence.DayRate
        : ContractEvidence.None;

    /// <summary>The board's job type as contract (true), permanent or temporary (false), or unknown (null).</summary>
    private static bool? BoardSaysContract(string? type) => type?.Trim().ToLowerInvariant() switch
    {
        "contract" => true,
        "permanent" or "temporary" or "temp" => false,
        _ => null,
    };

    /// <summary>
    /// One answer for a role from all its adverts: the mode most of them state, ties going to the more flexible
    /// (agencies often drop "hybrid" when rewriting). Conflicting IR35 statements cancel out.
    /// </summary>
    public static WorkArrangement ForRole(RoleCluster role)
    {
        var read = role.Listings.Select(Read).ToList();
        var mode = read.Where(r => r.Mode != WorkMode.Unknown).GroupBy(r => r.Mode)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key == WorkMode.Remote ? 0 : g.Key == WorkMode.Hybrid ? 1 : 2)
            .Select(g => g.Key).FirstOrDefault();
        var days = mode == WorkMode.Hybrid
            ? read.Where(r => r.OfficeDays is not null).GroupBy(r => r.OfficeDays).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault()
            : null;
        var stated = read.Where(r => r.Ir35 != Ir35.Unknown).Select(r => r.Ir35).Distinct().ToList();
        var ir35 = stated.Count == 1 ? stated[0] : Ir35.Unknown;
        var contract = read.Count(r => r.Contract) * 2 > read.Count || ir35 != Ir35.Unknown;
        return new(mode, days, contract, ir35);
    }

    private static int? OfficeDays(string text)
    {
        var m = DaysInOffice().Match(text);
        if (!m.Success) return null;
        var n = m.Groups["n"].Value switch
        {
            "one" or "1" => 1, "two" or "2" => 2, "three" or "3" => 3, "four" or "4" => 4, _ => 0,
        };
        return n == 0 ? null : n;
    }

    [GeneratedRegex(@"\b(fully|100%|completely|entirely|100 per cent)[ -]remote|\bremote[ -]first\b|\bremote only\b|\bfully home[ -]based\b")]
    private static partial Regex FullyRemote();

    // "Remote" alone is often technology ("remote desktop", "remote monitoring"), so it needs working words around
    // it, or to stand as a label: "(Remote)", "Developer - Remote", a location of "Remote".
    [GeneratedRegex(@"\bremote(ly)?[ -](working|work|role|position|job|opportunity|based|uk|within the uk|across the uk)\b|\b(work|working|based)( fully)? remotely\b|\(remote[^)]*\)|(^|[-–|,(.:]) ?remote\b(?! (access|desktop|monitoring|support|sensing|control|management|connectivity|services|users))|\bwork(ing)? from home\b|\bhome[ -]based\b|\bwfh\b")]
    private static partial Regex Remote();

    [GeneratedRegex(@"\b(not|no|isn't|non)[ -]remote\b|\bno remote\b|\bremote working is not\b")]
    private static partial Regex NotRemote();

    // "Hybrid" alone is often technology ("hybrid cloud", "hybrid apps").
    [GeneratedRegex(@"\bhybrid\b(?![ -](cloud|clouds|app|apps|application|applications|mobile|infrastructure|environment|environments|it|integration|on-prem|architecture|architectures|estate|solutions?|platforms?|systems?|networks?|identity|ad|azure|data|multi|deployments?|workloads?|models? of (cloud|deployment)))|\bdays? (a|per|each) (week|month) (in|on|at)\b|\bsplit between (home|office)")]
    private static partial Regex Hybrid();

    [GeneratedRegex(@"\b(?<n>[1-4]|one|two|three|four)(\s*-\s*[1-4])?\s*(x\s*)?days?\s*(a|per|each|/)?\s*(week|wk)?\s*(in|on|at|from)?\s*(the\s*)?(office|site|onsite|on-site)\b|\b(?<n>[1-4]|one|two|three|four)\s*days?\s*(in|on)\s*(the\s*)?(office|site)")]
    private static partial Regex DaysInOffice();

    [GeneratedRegex(@"\b(fully |100% |5 days (a week )?in the )?office[ -]based\b|\bfully on[ -]?site\b|\b5 days (a week |per week )?(in the office|on[ -]?site)\b|\bon[ -]?site (role|position|only)\b")]
    private static partial Regex Office();

    [GeneratedRegex(@"\b(5|five) days (a |per )?week (in the office|on[ -]?site)\b|\bfully (office[ -]based|on[ -]?site)\b")]
    private static partial Regex FullWeekInOffice();

    [GeneratedRegex(@"\boutside (of )?(the )?ir ?35\b|\bir ?35[:\s-]*(status[:\s-]*)?outside\b")]
    private static partial Regex OutsideIr35();

    // "Inside/outside IR35" or "IR35 status to be determined": the advert hasn't decided.
    [GeneratedRegex(@"\b(inside|outside)\s*(/|or|and)\s*(inside|outside)\b|\bir ?35[^.]{0,20}\b(tbc|tbd|to be (confirmed|determined))\b")]
    private static partial Regex Ir35Undecided();

    [GeneratedRegex(@"\b(inside|within) (of )?(the )?ir ?35\b|\bir ?35[:\s-]*(status[:\s-]*)?inside\b|\bcaught by ir ?35\b")]
    private static partial Regex InsideIr35();

    [GeneratedRegex(@"\bcontract(or)?\b|\bfreelance\b|\bday rate\b|\bper day\b|£\s?\d{3,4}\s?(p/?d|pd|/day|a day)\b|\binterim\b")]
    private static partial Regex Contract();

    [GeneratedRegex(@"\bpermanent\b|\bperm\b")]
    private static partial Regex Permanent();
}
