namespace RoleRadar.Core;

/// <summary>
/// What Companies House says about one advertiser, matched by name. Cached and re-checked monthly.
/// <see cref="Found"/> is false when no registered company has the same name: common for trading names,
/// sole traders and overseas firms, so it is never held against a role.
/// </summary>
public sealed class CompanyRecord
{
    /// <summary><see cref="Text.PosterKey"/> of the advertiser's name.</summary>
    public string PosterKey { get; set; } = "";
    public DateTimeOffset CheckedAt { get; set; }
    public bool Found { get; set; }

    public string? Number { get; set; }
    public string? Name { get; set; }

    /// <summary>Companies House status: active, dissolved, liquidation, administration, ...</summary>
    public string? Status { get; set; }

    public DateOnly? IncorporatedOn { get; set; }
    public DateOnly? CeasedOn { get; set; }
    public string? Locality { get; set; }

    /// <summary>Standard Industrial Classification codes, comma-separated.</summary>
    public string? SicCodes { get; set; }

    public bool IsActive => Status == "active";
    public bool IsClosed => CompanyChecks.IsClosedStatus(Status);
    public bool IsFailing => Status is "liquidation" or "administration" or "receivership" or "insolvency-proceedings" or "voluntary-arrangement";

    /// <summary>78xxx: employment placement, temporary staffing and other human-resources provision.</summary>
    public bool IsEmploymentAgency => (SicCodes ?? "").Split(',').Any(c => c.Trim().StartsWith("78", StringComparison.Ordinal));

    public string RegisterUrl => $"https://find-and-update.company-information.service.gov.uk/company/{Number}";

    public string StatusText => Status switch
    {
        null => "Unknown",
        "active" => "Active",
        "converted-closed" => "Closed",
        "insolvency-proceedings" => "Insolvency proceedings",
        "voluntary-arrangement" => "Voluntary arrangement",
        _ => char.ToUpperInvariant(Status[0]) + Status[1..].Replace('-', ' '),
    };
}

/// <summary>One result from a Companies House name search.</summary>
public sealed record CompanyCandidate(string Number, string Name, string Status, DateOnly? IncorporatedOn, DateOnly? CeasedOn, string? Locality);

public static class CompanyChecks
{
    public const int NewCompanyMonths = 6;
    public const int EstablishedYears = 2;

    public static bool IsClosedStatus(string? status) => status is "dissolved" or "converted-closed" or "closed" or "removed";

    /// <summary>
    /// Picks the register entry for an advertiser: only names that normalise to the same key count
    /// ("Acme Software Ltd" and "ACME SOFTWARE LIMITED"). Among those an active company wins, then the
    /// exact name, then the oldest. Returns null rather than guess.
    /// </summary>
    public static CompanyCandidate? BestMatch(string advertiser, IEnumerable<CompanyCandidate> candidates)
    {
        var key = Text.PosterKey(advertiser);
        if (key.Length == 0) return null;
        var exact = Text.Canonicalise(advertiser);
        // A dissolved company can't be the one placing live adverts: an advertiser whose only same-name entry is
        // dissolved trades through a company with another registered name ("Noir" is "Noir Consulting Limited").
        var open = candidates.Where(c => !IsClosedStatus(c.Status)).ToList();
        var same = open.Where(c => Text.PosterKey(c.Name) == key)
            .OrderByDescending(c => c.Status == "active")
            .ThenByDescending(c => Text.Canonicalise(c.Name) == exact)
            .ThenBy(c => c.IncorporatedOn ?? DateOnly.MaxValue)
            .FirstOrDefault();
        if (same is not null) return same;
        // Round 3, PR 06: a trading name is often the registered name less one trade word ("Noir" trades as "Noir
        // Consulting Limited"). Taken only when exactly one active company fits, never guessed between several.
        var trading = open.Where(c => c.Status == "active" && TradingNameOf(c.Name) == key).ToList();
        return trading.Count == 1 ? trading[0] : null;
    }

    /// <summary>Trade words a registered name may carry that its trading name drops.</summary>
    private static readonly string[] TradeWords =
        [" consulting", " consultancy", " consultants", " recruitment", " resourcing", " solutions", " technology", " technologies",
         " group", " uk", " partners", " associates", " search", " people", " talent", " digital", " international", " services", " global"];

    /// <summary>A registered name's key less one trailing trade word ("noir consulting" is "noir"); null when it has none.</summary>
    public static string? TradingNameOf(string registered)
    {
        var key = Text.PosterKey(registered);
        var word = TradeWords.FirstOrDefault(w => key.EndsWith(w, StringComparison.Ordinal) && key.Length > w.Length);
        return word is null ? null : key[..^word.Length].TrimEnd();
    }

    /// <summary>
    /// Score changes from the register, for every advertiser of a role. Each comes with the evidence,
    /// and the wording allows for a firm trading under a name that matches an old company.
    /// </summary>
    /// <param name="kindOf">The kind of advertiser behind each advert (round 4, PR 12); null trusts the job board's flag.</param>
    public static IEnumerable<(SignalFlag Flag, int Penalty)> Flags(RoleCluster role, Func<string, CompanyRecord?> lookup, DateTimeOffset now,
        Func<JobListing, AdvertiserKind>? kindOf = null)
    {
        kindOf ??= AdvertiserTypes.Plain;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var seen = new HashSet<string>();
        foreach (var listing in role.Listings)
        {
            var company = lookup(listing.Company);
            if (company is not { Found: true } || !seen.Add(company.PosterKey)) continue;
            var who = listing.Company;

            // Records stored before dissolved matches were ruled out are rechecked; until then they count for nothing.
            if (company.IsClosed) continue;
            if (company.IsFailing)
            {
                yield return (new("company-failing", FlagSeverity.Warning,
                    $"{who} ({company.Name}) is in {company.StatusText.ToLowerInvariant()} on Companies House."), 15);
            }
            else if (company.IncorporatedOn is { } born && born > today.AddMonths(-NewCompanyMonths))
            {
                var weeks = Math.Max(1, (today.DayNumber - born.DayNumber) / 7);
                yield return (new("company-new", FlagSeverity.Warning,
                    $"{who} was registered on Companies House only {weeks} week{(weeks == 1 ? "" : "s")} ago ({born:d MMM yyyy}). " +
                    "New firms hire too, but fake ones are always new."), 10);
            }
            else if (company.IsActive && kindOf(listing) == AdvertiserKind.DirectEmployer)
            {
                if (company.IsEmploymentAgency)
                {
                    yield return (new("company-is-agency", FlagSeverity.Info,
                        $"{who} posted this as the employer, but Companies House lists it as a recruitment business, " +
                        "so the real employer may not be named."), 5);
                }
                else if (company.IncorporatedOn is { } since && since <= today.AddYears(-EstablishedYears))
                {
                    yield return (new("company-verified", FlagSeverity.Positive,
                        $"{who} is an active company on Companies House (no. {company.Number}), registered in {since:yyyy}."), -5);
                }
            }
        }
    }
}
