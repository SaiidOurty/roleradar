namespace RoleRadar.Core;

/// <summary>What a job board's details call says about one advert beyond the search result.</summary>
/// <param name="Applications">Applications made through the job board so far, when it says.</param>
/// <param name="FullText">The whole advert, read for signals and then dropped: full advert text is never stored.</param>
/// <param name="Lines">The same text one paragraph, heading or list item per line ("- " for items), for readers that
/// need the advert's layout (#162); also dropped after reading. Null means use <paramref name="FullText"/>.</param>
public sealed record AdvertDetails(
    string? SalaryType, string? ContractType, DateTimeOffset? ExpiresAt, string? ApplyUrl, string FullText, int? Applications = null,
    string? Lines = null);

/// <summary>
/// Reads the full text of an advert once, when its details are fetched, and keeps only signal codes.
/// Each reader turns text into codes; a check that needs the full advert adds a reader here.
/// </summary>
public static class AdvertText
{
    private static readonly Func<string, IEnumerable<string>>[] Readers =
    [
        text => ScamDetector.Check(text).Select(f => f.Code),
        VisaChecks.Codes,
        TrainingScheme.Codes,
        ArrangementText.Codes,
    ];

    /// <summary>
    /// The codes the text produces, comma separated for storage; empty when there are none. Hard requirements are read
    /// from <paramref name="lines"/> (one paragraph or list item per line) when given, as they skip hedged sentences.
    /// </summary>
    public static string Signals(string fullText, string? lines = null) =>
        string.Join(',', Readers.SelectMany(read => read(fullText)).Concat(HardRequirements.Codes(lines ?? fullText)).Distinct());

    /// <summary>Stored codes back as a list.</summary>
    public static IReadOnlyList<string> Codes(string? stored) =>
        string.IsNullOrEmpty(stored) ? [] : stored.Split(',', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Records the details on the listing. The details' expiry date replaces the search result's; the rest
    /// fills fields the search result doesn't have.
    /// </summary>
    public static void Apply(JobListing listing, AdvertDetails? details, DateTimeOffset now)
    {
        listing.DetailsReadAt = now;
        if (details is null)
        {
            // The board has no job for this advert any more: it's closed (#165), since when it first said so.
            listing.ClosedAt ??= now;
            return;
        }
        listing.ClosedAt = null;
        listing.SalaryType = details.SalaryType;
        listing.ContractType = details.ContractType;
        listing.ApplyUrl = details.ApplyUrl;
        listing.ApplicationCount = details.Applications ?? listing.ApplicationCount;
        listing.ExpiresAt = details.ExpiresAt ?? listing.ExpiresAt;
        listing.TextSignals = Signals(details.FullText, details.Lines);
        listing.SkillNeeds = SkillNeeds.Store(SkillNeeds.Read(details.Lines ?? details.FullText));
        listing.Fingerprint = AdvertFingerprint.Of(details.FullText, listing.Location);
    }
}
