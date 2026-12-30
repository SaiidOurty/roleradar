namespace RoleRadar.Core;

public enum JobSource { Reed, Adzuna, Demo, Greenhouse }

public enum PosterType { Unknown, Agency, DirectEmployer }

public enum Seniority { Unknown, Junior, Mid, Senior, Lead }

/// <summary>
/// One advert as seen on one job board. The same underlying role usually appears
/// as several listings (one per agency, plus reposts).
/// </summary>
public sealed class JobListing
{
    public int Id { get; set; }
    public JobSource Source { get; set; }
    public string ExternalId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Company { get; set; } = "";
    public PosterType PosterType { get; set; }

    /// <summary>
    /// Category of the search that first found this advert: the fallback when its title is vague
    /// ("Lead Software Engineer"). Null for adverts stored before categories, which all came from .NET searches.
    /// </summary>
    public string? SearchCategory { get; set; }
    public string Location { get; set; } = "";
    public decimal? SalaryMin { get; set; }
    public decimal? SalaryMax { get; set; }

    /// <summary>True when the job board guessed the salary rather than the advertiser stating it.</summary>
    public bool SalaryIsPredicted { get; set; }

    /// <summary>Short description snippet. Full advert text is not stored or republished.</summary>
    public string Description { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTimeOffset? PostedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset FirstSeenAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }

    /// <summary>
    /// When this advert went up: the job board's posting date when it is earlier than Role Radar's first sighting
    /// (an advert can run for weeks before a search finds it), otherwise that sighting.
    /// </summary>
    public DateTimeOffset AdvertisedFrom => PostedAt is { } posted && posted < FirstSeenAt ? posted : FirstSeenAt;
    public int TimesSeen { get; set; } = 1;

    /// <summary>When the board's details call was read for this advert; null until it has been.</summary>
    public DateTimeOffset? DetailsReadAt { get; set; }

    /// <summary>
    /// When the board's details call first had no job for this advert (#165): it's closed, even if the board's search
    /// still returns it. Null while open; cleared if the details call finds the job again. See <see cref="AdvertClosure"/>.
    /// </summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>
    /// When the advert's page on its job board was last checked and answered (fix prompt round 2, PR 4); null until it has
    /// been. A page that has gone closes the advert (<see cref="AdvertClosure.Record"/>).
    /// </summary>
    public DateTimeOffset? PageCheckedAt { get; set; }

    /// <summary>The board's pay period ("per annum", "per day"), from the details call.</summary>
    public string? SalaryType { get; set; }

    /// <summary>The board's contract type ("permanent", "contract", "temporary"), from the details call.</summary>
    public string? ContractType { get; set; }

    /// <summary>Where applying actually happens when it's off the job board: often the real employer's careers site.</summary>
    public string? ApplyUrl { get; set; }

    /// <summary>
    /// Applications made through the job board, as of <see cref="DetailsReadAt"/>. Applications on an employer's own
    /// site aren't counted, and one person may apply to several adverts for the same role.
    /// </summary>
    public int? ApplicationCount { get; set; }

    /// <summary>Signal codes read from the full advert text (see <see cref="AdvertText"/>); the text itself is not kept.</summary>
    public string? TextSignals { get; set; }

    /// <summary>
    /// Skills the full advert calls essential or nice to have (#162), stored by <see cref="Core.SkillNeeds.Store"/>. Null until
    /// the advert has been read for them; empty when it was read and names no known skill.
    /// </summary>
    public string? SkillNeeds { get; set; }

    /// <summary>
    /// A fingerprint of the full advert text (#215), stored by <see cref="AdvertFingerprint.Of"/>: what finds copies of one
    /// advert in other towns or by other agencies. Null until the advert has been read for it; empty when it was read and
    /// had too little text.
    /// </summary>
    public string? Fingerprint { get; set; }

    /// <summary>The site applications go to when it isn't the job board, such as "careers.acme.co.uk".</summary>
    public string? ApplyHost => Uri.TryCreate(ApplyUrl, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : null;

    public bool HasDisclosedSalary =>
        !SalaryIsPredicted && (SalaryMin is > 0 || SalaryMax is > 0);

    /// <summary>
    /// The advertiser's stated range, with a single figure used for both ends;
    /// null when no salary was stated (or the board only predicted one).
    /// </summary>
    public (decimal Min, decimal Max)? SalaryRange =>
        HasDisclosedSalary ? (SalaryMin ?? SalaryMax!.Value, SalaryMax ?? SalaryMin!.Value) : null;

    /// <summary>
    /// The stated range when it's an annual salary: not a day rate (by the board's pay period, or by size when that's
    /// unknown), not a guess. What visa thresholds and pay sanity checks compare against.
    /// </summary>
    public (decimal Min, decimal Max)? AnnualSalaryRange => Pay.Of(this) is { Period: PayPeriod.Year } pay ? (pay.Min, pay.Max) : null;

    public string SourceKey => $"{Source}:{ExternalId}";
}

public sealed record SalaryEstimate(decimal P25, decimal Median, decimal P75, int SampleSize);

public enum FlagSeverity { Positive, Info, Warning, High }

/// <param name="Points">What this signal added to (positive) or took off (negative) the baseline score; 0 for information only.</param>
public sealed record SignalFlag(string Code, FlagSeverity Severity, string Message, int Points = 0);

public enum Verdict { LikelyReal, MixedSignals, TreatWithCaution }

public static class VerdictText
{
    /// <summary>How a verdict reads to people: "Likely real", "Mixed signals", "Treat with caution".</summary>
    public static string Label(this Verdict verdict) => verdict switch
    {
        Verdict.LikelyReal => "Likely real",
        Verdict.MixedSignals => "Mixed signals",
        _ => "Treat with caution",
    };
}

public sealed record RoleSignal(int Score, Verdict Verdict, IReadOnlyList<SignalFlag> Flags)
{
    /// <summary>The baseline plus every flag's points, before the score is held between 0 and 100.</summary>
    public int Unclamped => SignalScorer.Baseline + Flags.Sum(f => f.Points);
}
