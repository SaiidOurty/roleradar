using System.Text;

namespace RoleRadar.Core;

/// <summary>One organisation on the Home Office register of licensed sponsors (workers).</summary>
/// <param name="SkilledWorker">Licensed for the Skilled Worker route, the one most tech hires need.</param>
/// <param name="ARated">An A rating; a B-rated sponsor can't assign new visas until it improves.</param>
/// <param name="Key">The name as <see cref="VisaSponsors.Key"/> files it.</param>
/// <param name="ListedOn">The date of the register it was read from.</param>
public sealed record VisaSponsor(string Key, string Name, string Town, bool SkilledWorker, bool ARated, DateOnly ListedOn)
{
    /// <summary>Can sponsor a Skilled Worker visa today.</summary>
    public bool CanSponsor => SkilledWorker && ARated;
}

public static class VisaSponsors
{
    // Legal-form words only: unlike Text.PosterKey, descriptive words such as "Solutions" or "Group" are kept,
    // because a badge on the wrong company would mislead someone planning a visa.
    private static readonly HashSet<string> LegalWords = ["limited", "ltd", "plc", "llp", "lp", "uk", "the", "inc", "co", "company", "gb"];

    /// <summary>The name with case, punctuation and legal form set aside: "F-Secure (UK) Limited" is "f secure".</summary>
    public static string Key(string? name)
    {
        var words = Text.Canonicalise(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !LegalWords.Contains(w));
        return string.Join(' ', words);
    }

    /// <summary>
    /// The employer itself advertises the role and can sponsor a Skilled Worker visa today. An agency's own licence
    /// says nothing about its client, so agency adverts never count.
    /// </summary>
    public static bool SponsorsRole(RoleCluster role, IReadOnlyDictionary<string, VisaSponsor> register,
        Func<string, CompanyRecord?>? companies = null) =>
        role.Listings.Any(l => EmployerSponsor(l, register, companies) is { CanSponsor: true });

    /// <summary>
    /// The register entry of the employer behind an advert, or null when the advertiser isn't that employer: an
    /// agency, a job board or hiring platform posting as the employer, or a firm Companies House files as a
    /// recruitment business. Their own licence covers their staff, not the jobs they advertise.
    /// </summary>
    public static VisaSponsor? EmployerSponsor(JobListing listing, IReadOnlyDictionary<string, VisaSponsor> register,
        Func<string, CompanyRecord?>? companies = null)
    {
        if (listing.PosterType != PosterType.DirectEmployer) return null;
        var key = Key(listing.Company);
        if (JobBoards.Contains(key) || companies?.Invoke(listing.Company) is { Found: true, IsEmploymentAgency: true }) return null;
        return register.GetValueOrDefault(key);
    }

    // Job boards and hiring platforms that Reed sometimes lists as the employer, keyed as Key() files them.
    private static readonly HashSet<string> JobBoards =
    [
        "efinancialcareers", "hackajob", "jobsite", "cwjobs", "totaljobs", "indeed", "reed", "reed co", "linkedin", "glassdoor",
        "cv library", "cv-library", "technojobs", "jobserve", "dice", "otta", "welcome to the jungle", "talent com", "adzuna",
        "monster", "guardian jobs", "workinstartups", "hired", "jobgether", "builtin", "built in", "jooble", "simplyhired",
    ];

    /// <summary>
    /// Reads the register CSV (Organisation Name, Town/City, County, Type &amp; Rating, Route) into a lookup by
    /// <see cref="Key"/>. "X Ltd T/A Y" is filed under both X and Y. An organisation listed for several routes or
    /// sites becomes one entry.
    /// </summary>
    public static Dictionary<string, VisaSponsor> Index(IEnumerable<string> csvLines, DateOnly listedOn = default)
    {
        var index = new Dictionary<string, VisaSponsor>(StringComparer.Ordinal);
        foreach (var fields in Records(csvLines).Skip(1))
        {
            if (fields.Count < 5) continue;
            var name = fields[0].Trim();
            var entry = new VisaSponsor("", name, fields[1].Trim(),
                fields[4].Contains("Skilled Worker", StringComparison.OrdinalIgnoreCase),
                fields[3].Contains("A rating", StringComparison.OrdinalIgnoreCase), listedOn);
            foreach (var part in TradingNames(name))
            {
                var key = Key(part);
                if (key.Length == 0) continue;
                index[key] = index.TryGetValue(key, out var seen)
                    ? seen with { SkilledWorker = seen.SkilledWorker || entry.SkilledWorker, ARated = seen.ARated || entry.ARated }
                    : entry with { Key = key };
            }
        }
        return index;
    }

    private static IEnumerable<string> TradingNames(string name)
    {
        var parts = System.Text.RegularExpressions.Regex.Split(name, @"\s+(?:t/a|trading as)\s+", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return parts.Length > 1 ? parts.Prepend(name) : parts;
    }

    /// <summary>CSV records, honouring quoted fields with commas, doubled quotes and line breaks.</summary>
    public static IEnumerable<List<string>> Records(IEnumerable<string> lines)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        foreach (var line in lines)
        {
            for (var i = 0; i < line.Length; i++)
            {
                var ch = line[i];
                if (quoted)
                {
                    if (ch != '"') field.Append(ch);
                    else if (i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; }
                    else quoted = false;
                }
                else if (ch == '"') quoted = true;
                else if (ch == ',') { fields.Add(field.ToString()); field.Clear(); }
                else field.Append(ch);
            }
            if (quoted) { field.Append(' '); continue; }   // a quoted field runs on to the next line
            fields.Add(field.ToString());
            field.Clear();
            yield return fields;
            fields = [];
        }
    }
}
