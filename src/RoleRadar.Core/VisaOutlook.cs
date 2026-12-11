using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>What the adverts themselves say about visa sponsorship.</summary>
public enum SponsorshipWording { NotMentioned, Offered, Refused }

/// <summary>How a role's stated annual pay compares with the Skilled Worker salary thresholds.</summary>
public enum VisaPay
{
    /// <summary>No annual salary stated (none at all, or only a day rate), so it can't be compared.</summary>
    Unknown,
    /// <summary>The whole range is at or above the general threshold.</summary>
    Meets,
    /// <summary>The range straddles the general threshold: it depends where in the range the offer lands.</summary>
    Partly,
    /// <summary>Below the general threshold, but at or above the lower floor for new entrants (graduates, under-26s).</summary>
    NewEntrantOnly,
    /// <summary>Below even the new-entrant floor.</summary>
    Below,
}

/// <summary>
/// The visa picture for one role: is the employer a licensed sponsor, what do its adverts say about
/// sponsorship, and does the stated pay reach the Skilled Worker thresholds.
/// </summary>
/// <param name="Licensed">The employer advertises the role itself and is an A-rated Skilled Worker sponsor.</param>
public sealed record VisaOutlook(bool Licensed, SponsorshipWording Wording, VisaPay Pay)
{
    /// <summary>A licence and no advert saying it won't sponsor: the roles the visa filter shows.</summary>
    public bool Sponsors => Licensed && Wording != SponsorshipWording.Refused;

    /// <summary>The licensed employer's own adverts say it won't sponsor this role: a licence is not a promise.</summary>
    public bool LicensedButRefuses => Licensed && Wording == SponsorshipWording.Refused;
}

public static partial class VisaChecks
{
    /// <summary>General Skilled Worker salary threshold (from 22 July 2025). An occupation's going rate can be higher.</summary>
    public const decimal GeneralThreshold = 41_700m;

    /// <summary>The floor for new entrants: graduates, under-26s and some others get a reduced threshold.</summary>
    public const decimal NewEntrantThreshold = 33_400m;

    public const string Edition = "thresholds from 22 July 2025";
    public const string GuidanceUrl = "https://www.gov.uk/skilled-worker-visa/your-job";

    public const string RefusedCode = "visa.refused";
    public const string OfferedCode = "visa.offered";

    public static VisaOutlook For(RoleCluster role, bool licensed) =>
        new(licensed, Wording(role), PayAgainstThreshold(role));

    /// <summary>A refusal in any advert wins: one "no sponsorship" outweighs a general "we sponsor" line elsewhere.</summary>
    public static SponsorshipWording Wording(RoleCluster role)
    {
        var said = role.Listings.Select(Wording).ToList();
        return said.Contains(SponsorshipWording.Refused) ? SponsorshipWording.Refused
            : said.Contains(SponsorshipWording.Offered) ? SponsorshipWording.Offered
            : SponsorshipWording.NotMentioned;
    }

    /// <summary>One advert: its title and snippet, plus what its full text said when the details were read.</summary>
    public static SponsorshipWording Wording(JobListing listing)
    {
        var codes = AdvertText.Codes(listing.TextSignals);
        var snippet = Read($"{listing.Title}\n{listing.Description}");
        if (snippet == SponsorshipWording.Refused || codes.Contains(RefusedCode)) return SponsorshipWording.Refused;
        return snippet == SponsorshipWording.Offered || codes.Contains(OfferedCode) ? SponsorshipWording.Offered : SponsorshipWording.NotMentioned;
    }

    /// <summary>What a piece of advert text says about sponsorship. A refusal is checked first: "no sponsorship available".</summary>
    public static SponsorshipWording Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return SponsorshipWording.NotMentioned;
        var lower = text.ToLowerInvariant();
        if (Refusal().IsMatch(lower)) return SponsorshipWording.Refused;
        return Offer().IsMatch(lower) ? SponsorshipWording.Offered : SponsorshipWording.NotMentioned;
    }

    /// <summary>The code <see cref="AdvertText"/> keeps for the full text, if it says anything about sponsorship.</summary>
    public static IEnumerable<string> Codes(string text) => Read(text) switch
    {
        SponsorshipWording.Refused => [RefusedCode],
        SponsorshipWording.Offered => [OfferedCode],
        _ => [],
    };

    /// <summary>
    /// The stated annual range against the thresholds. Day rates are left out: contract roles are rarely sponsored and
    /// a day rate isn't a salary. Estimates are left out too: a visa decision needs the employer's own figure.
    /// </summary>
    public static VisaPay PayAgainstThreshold(RoleCluster role)
    {
        var annual = role.Listings
            .Where(l => l.SalaryType is null or "per annum")
            .Select(l => l.SalaryRange)
            .OfType<(decimal Min, decimal Max)>()
            .Where(r => r.Min > Pay.DayRateCeiling)
            .ToList();
        if (annual.Count == 0) return VisaPay.Unknown;
        var (min, max) = (annual.Min(r => r.Min), annual.Max(r => r.Max));
        return min >= GeneralThreshold ? VisaPay.Meets
            : max >= GeneralThreshold ? VisaPay.Partly
            : max >= NewEntrantThreshold ? VisaPay.NewEntrantOnly
            : VisaPay.Below;
    }

    // "Unable to sponsor", "cannot offer visa sponsorship", "no sponsorship", "without sponsorship",
    // "sponsorship is not available", "must already have the right to work in the UK".
    [GeneratedRegex(@"\b(unable to|cannot|can ?not|can't|won't|will not|do not|don't|does not|doesn't|are not able to|is not able to|not able to)\s+(offer|provide|support|consider|accept)?\s*(any\s+|applicants?\s+(who\s+)?(require|need)\s+)?(visa\s+)?sponsor(ship|ing)?\b" +
                    @"|\b(no|without(\s+the\s+need\s+for)?|not\s+offering)\s+(visa\s+)?sponsorship\b" +
                    @"|\bsponsorship\s+(is\s+)?(not|isn't)\s+(available|offered|provided|possible)\b" +
                    @"|\b(must|need to|should)\s+(already\s+)?(have|hold)\s+(the\s+)?(full\s+|existing\s+|current\s+)?right to work in the uk\b")]
    private static partial Regex Refusal();

    // "Visa sponsorship available", "we can offer sponsorship", "sponsorship provided", "we sponsor visas".
    [GeneratedRegex(@"\b(visa\s+)?sponsorship\s+(is\s+)?(available|offered|provided|can be (offered|provided)|considered)\b" +
                    @"|\b(can|will|able to|happy to|are able to)\s+(offer|provide|consider)\s+(visa\s+)?sponsorship\b" +
                    @"|\bwe\s+(can\s+|will\s+)?sponsor\s+(skilled worker\s+)?visas?\b")]
    private static partial Regex Offer();
}
