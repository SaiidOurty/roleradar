namespace RoleRadar.Core;

/// <summary>One employer's gender pay gap report (round 4, PR 19), from the government's gender pay gap service.</summary>
/// <param name="Size">The size band the employer reported ("1,000 to 4,999").</param>
/// <param name="MedianHourlyGap">Median hourly pay gap in percent (positive: men paid more); null when not given.</param>
public sealed record PayGapReport(string CompanyNumber, string EmployerId, string Name, string Size, decimal? MedianHourlyGap, decimal? MeanHourlyGap)
{
    /// <summary>The employer's own page on the service.</summary>
    public string Url => $"https://gender-pay-gap.service.gov.uk/employers/{Uri.EscapeDataString(EmployerId)}";
}

/// <summary>An employer on the Disability Confident list, at level Committed, Employer or Leader (round 4, PR 19).</summary>
public sealed record DisabilityConfidentEntry(string Name, string Level);

/// <summary>What the official lists say about one direct employer: either part may be unknown.</summary>
public sealed record EmployerFactsFound(PayGapReport? PayGap, DisabilityConfidentEntry? DisabilityConfident)
{
    public bool Any => PayGap is not null || DisabilityConfident is not null;
}

/// <summary>
/// Facts about employers from two official lists (round 4, PR 19), both under the Open Government Licence v3.0. The pay
/// gap is matched by company number only; Disability Confident has no numbers, so it is matched by name, exactly (case and
/// spacing aside), and a name listed twice with different levels counts as unsure and shows nothing. Only for direct
/// employers: an agency's own facts say nothing about its client.
/// </summary>
public sealed class EmployerFacts
{
    private readonly Dictionary<string, PayGapReport> _payGaps;
    private readonly Dictionary<string, DisabilityConfidentEntry?> _disabilityConfident;

    /// <param name="payGapYear">The snapshot year of the pay gap reports (5 April of that year).</param>
    /// <param name="disabilityConfidentListed">When the Disability Confident list was published.</param>
    public EmployerFacts(IEnumerable<PayGapReport> payGaps, int payGapYear, IEnumerable<DisabilityConfidentEntry> disabilityConfident, DateOnly disabilityConfidentListed)
    {
        _payGaps = payGaps.GroupBy(p => CompanyNumber(p.CompanyNumber)!).ToDictionary(g => g.Key, g => g.First());
        // A name with two different levels is ambiguous: kept as null, so it shows nothing.
        _disabilityConfident = disabilityConfident.GroupBy(e => NameKey(e.Name))
            .ToDictionary(g => g.Key, g => g.Select(e => e.Level).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? g.First() : null);
        PayGapYear = payGapYear;
        DisabilityConfidentListed = disabilityConfidentListed;
    }

    public static readonly EmployerFacts None = new([], 0, [], default);

    public int PayGapYear { get; }
    public DateOnly DisabilityConfidentListed { get; }
    public int PayGapCount => _payGaps.Count;
    public int DisabilityConfidentCount => _disabilityConfident.Count;

    public const string PayGapSource = "https://gender-pay-gap.service.gov.uk/viewing/download";
    public const string DisabilityConfidentSource = "https://www.gov.uk/government/publications/disability-confident-employers-that-have-signed-up";

    /// <summary>The report filed under this company number; null when none is, or the number is missing.</summary>
    public PayGapReport? PayGapFor(string? companyNumber) =>
        CompanyNumber(companyNumber) is { } number ? _payGaps.GetValueOrDefault(number) : null;

    /// <summary>
    /// The entry whose name is exactly one of <paramref name="names"/> (the advertiser's name, its registered name); null
    /// when none is, or the names find different entries.
    /// </summary>
    public DisabilityConfidentEntry? DisabilityConfidentFor(params string?[] names)
    {
        var found = names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => NameKey(n!)).Distinct()
            .Where(_disabilityConfident.ContainsKey).Select(k => _disabilityConfident[k]).Distinct().ToList();
        return found is [{ } only] ? only : null;
    }

    /// <summary>
    /// The facts for an advert's employer, or none when the advertiser isn't known to be the employer (an agency, a job
    /// board, a training provider or unclear).
    /// </summary>
    public EmployerFactsFound For(AdvertiserKind kind, string advertiser, CompanyRecord? company)
    {
        if (kind != AdvertiserKind.DirectEmployer) return new(null, null);
        var registered = company is { Found: true } ? company : null;
        return new(PayGapFor(registered?.Number), DisabilityConfidentFor(advertiser, registered?.Name));
    }

    /// <summary>A company number as Companies House writes it: upper case, eight characters (numbers padded with zeros).</summary>
    public static string? CompanyNumber(string? number)
    {
        var n = (number ?? "").Trim().ToUpperInvariant();
        if (n.Length == 0) return null;
        if (n.All(char.IsAsciiDigit) && n.Length < 8) n = n.PadLeft(8, '0');
        return n.Length == 8 && n.All(char.IsAsciiLetterOrDigit) ? n : null;
    }

    /// <summary>A name for exact matching: only case and runs of spaces are ignored.</summary>
    public static string NameKey(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
}
