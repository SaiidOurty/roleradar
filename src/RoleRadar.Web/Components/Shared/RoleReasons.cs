using RoleRadar.Core;

namespace RoleRadar.Web.Components.Shared;

/// <summary>
/// A role's score reasons in a few words each, for the role list (#168): the card shows the one or two that moved the
/// score most ("Direct employer · First advertised 3 days ago"), so people can tell roles apart without opening them.
/// </summary>
public static class RoleReasons
{
    /// <summary>How many reasons a card shows.</summary>
    public const int OnCard = 2;

    /// <summary>The flags that moved the score most, biggest first; flags worth no points are labels, not reasons.</summary>
    public static IReadOnlyList<SignalFlag> Top(RoleSignal signal, int max = OnCard) =>
        signal.Flags
            .Select((flag, index) => (flag, index))
            .Where(x => x.flag.Points != 0)
            .OrderByDescending(x => Math.Abs(x.flag.Points)).ThenBy(x => x.index)
            .Take(max)
            .Select(x => x.flag)
            .ToList();

    /// <summary>The card's reasons line; empty when nothing moved the score.</summary>
    public static string Line(RoleView role, DateTimeOffset now) =>
        string.Join(" · ", Top(role.Signal).Select(f => Short(f, role.Cluster, now)));

    /// <summary>One flag in a few words, using the role for numbers the flag's message spells out in full.</summary>
    public static string Short(SignalFlag flag, RoleCluster role, DateTimeOffset now) => flag.Code switch
    {
        "direct-employer" => "Direct employer",
        "agency-only" => "Agency only",
        "multi-agency" => "Same role, several agencies",
        "many-places" => "Copied into many places",
        "copied-advert" => "Same advert in many places",
        "contract-no-rate" => "Contract, no rate stated",
        "visa-sponsor" => "Licensed visa sponsor",
        "multi-location" => "Listed in several places",
        "reposted" => role.RepostCount > 1 ? $"Re-posted {role.RepostCount} times" : "Re-posted",
        "long-running" => $"Open {(int)(now - role.FirstAdvertisedAt).TotalDays} days",
        "fresh" => "New this week",   // the card already says when it was first advertised
        "hidden-salary" => "Salary hidden",
        "company-verified" => "Established company",
        "company-new" => "Newly registered company",
        "company-failing" => "Company in difficulty",
        "company-is-agency" => "An agency posting as the employer",
        _ when flag.Code.StartsWith(ScamDetector.CodePrefix, StringComparison.Ordinal) => "Scam warning",
        _ => flag.Code,
    };
}
