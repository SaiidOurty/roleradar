using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// Work mode, office days and seniority read from the full advert (#163), for adverts whose title and job-board snippet
/// don't say. A reader of <see cref="AdvertText"/>: it runs once when the details are fetched and only its codes are
/// kept. The full text is noisier than the snippet ("mentor junior developers", "some work from home"), so it is read
/// more strictly: a passing mention doesn't count, only wording about this role.
/// </summary>
public static partial class ArrangementText
{
    public const string ModePrefix = "mode.";
    public const string OfficeDaysPrefix = "office-days.";
    public const string LevelPrefix = "level.";

    /// <summary>The codes the advert gives: at most one work mode, its office days when hybrid, and at most one level.</summary>
    public static IEnumerable<string> Codes(string fullText)
    {
        var text = fullText.ToLowerInvariant().Replace('’', '\'');
        var (mode, days) = ModeOf(text);
        if (mode != WorkMode.Unknown) yield return ModePrefix + mode.ToString().ToLowerInvariant();
        if (mode == WorkMode.Hybrid && days is { } d) yield return OfficeDaysPrefix + d;
        if (LevelOf(text) is { } level and not Seniority.Unknown) yield return LevelPrefix + level.ToString().ToLowerInvariant();
    }

    /// <summary>The work mode in stored codes, or Unknown.</summary>
    public static WorkMode Mode(IEnumerable<string> codes) =>
        codes.Where(c => c.StartsWith(ModePrefix, StringComparison.Ordinal))
            .Select(c => Enum.TryParse<WorkMode>(c[ModePrefix.Length..], ignoreCase: true, out var m) ? m : WorkMode.Unknown)
            .FirstOrDefault();

    /// <summary>The office days in stored codes, or null.</summary>
    public static int? OfficeDays(IEnumerable<string> codes) =>
        codes.Where(c => c.StartsWith(OfficeDaysPrefix, StringComparison.Ordinal))
            .Select(c => int.TryParse(c[OfficeDaysPrefix.Length..], out var n) ? n : (int?)null)
            .FirstOrDefault();

    /// <summary>The level in stored codes, or Unknown.</summary>
    public static Seniority Level(IEnumerable<string> codes) =>
        codes.Where(c => c.StartsWith(LevelPrefix, StringComparison.Ordinal))
            .Select(c => Enum.TryParse<Seniority>(c[LevelPrefix.Length..], ignoreCase: true, out var s) ? s : Seniority.Unknown)
            .FirstOrDefault();

    /// <summary>
    /// The pattern from the clearest wording first: fully remote or a full week in the office, then office days or
    /// "hybrid", then a remote role or an on-site one.
    /// </summary>
    private static (WorkMode Mode, int? Days) ModeOf(string text)
    {
        var days = WorkArrangements.OfficeDaysIn(text) ?? DaysAt(text);
        var mode =
            WorkArrangements.FullyRemote().IsMatch(text) ? WorkMode.Remote
            : WorkArrangements.FullWeekInOffice().IsMatch(text) ? WorkMode.Office
            : days is not null || WorkArrangements.Hybrid().IsMatch(text) ? WorkMode.Hybrid
            : RemoteRole().IsMatch(text) && !WorkArrangements.NotRemote().IsMatch(text) ? WorkMode.Remote
            : WorkArrangements.Office().IsMatch(text) || OnSite().IsMatch(text) ? WorkMode.Office
            : WorkMode.Unknown;
        return (mode, mode == WorkMode.Hybrid ? days : null);
    }

    /// <summary>"Two days a week from our Leeds office": days with a few words before the office.</summary>
    private static int? DaysAt(string text) =>
        new[] { DaysAtOffice(), OnSiteDays(), DaysToSite(), DaysInBrackets() }.Select(p => p.Match(text)).FirstOrDefault(m => m.Success) is { } found
            ? Number(found.Groups["n"].Value) : null;

    private static int? Number(string word) => word switch
    {
        "one" or "1" => 1, "two" or "2" => 2, "three" or "3" => 3, "four" or "4" => 4, _ => null,
    };

    /// <summary>
    /// The level the advert gives this role: the one it names most often ("looking for a Senior Data Engineer", "our
    /// graduate scheme"), else from the experience it asks for (up to 1 year junior, 2 to 4 mid, 5 or more senior; the
    /// middle of a range such as "1-4 years").
    /// </summary>
    private static Seniority? LevelOf(string text)
    {
        if (LevelLabel().Match(text) is { Success: true } label) return Named(label.Groups["level"].Value);
        var named = RoleLevel().Matches(text).Select(m => Named(m.Groups["level"].Value))
            .Concat(GraduateScheme().Matches(text).Select(_ => Seniority.Junior))
            .GroupBy(s => s).OrderByDescending(g => g.Count()).Select(g => (Seniority?)g.Key).FirstOrDefault();
        if (named is not null) return named;
        if (YearsOfExperience().Match(text) is not { Success: true } years) return null;
        var from = YearsIn(years.Groups["n"].Value);
        var to = years.Groups["to"].Success ? YearsIn(years.Groups["to"].Value) : from;
        return ((from + to) / 2) switch
        {
            null => null,
            <= 1 => Seniority.Junior,
            <= 4 => Seniority.Mid,
            <= 20 => Seniority.Senior,
            _ => null,
        };
    }

    private static int? YearsIn(string n) => n switch
    {
        "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
        _ => decimal.TryParse(n, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d) ? (int)d : null,
    };

    private static Seniority Named(string level) => level switch
    {
        "junior" or "graduate" or "trainee" or "apprentice" => Seniority.Junior,
        _ when level.StartsWith("entry", StringComparison.Ordinal) => Seniority.Junior,
        "senior" => Seniority.Senior,
        "lead" or "principal" => Seniority.Lead,
        _ => Seniority.Mid,   // mid, mid-level, midlevel, intermediate
    };

    [GeneratedRegex(@"\bfully remote\b|\b(largely|mainly|mostly|predominantly) remote\b|\b(location|working arrangement|working pattern|working model|work model|arrangement):?\s*remote\b|\bremote \(uk\)|\bremote[ -](role|position|job|opportunity|based)\b|\bwork(ing)? (fully )?remotely\b|\buk[ -]remote\b|\bremote,? uk\b")]
    private static partial Regex RemoteRole();

    [GeneratedRegex(@"\b(role|position|job) is (fully |based )?(on[ -]?site|office[ -]based)\b|\bon[ -]?site in [a-z]|\|\s*on[ -]?site\s*\||\bon[ -]?site (5|five) days\b|\b(5|five) days (in|at) (the )?office\b")]
    private static partial Regex OnSite();

    /// <summary>"London (3 days a week)": a place followed by its office days in brackets.</summary>
    [GeneratedRegex(@"\((?<n>[1-4]|one|two|three|four)\s*days?\s*(a|per|each)\s*week\)")]
    private static partial Regex DaysInBrackets();

    [GeneratedRegex(@"\b(?<n>[1-4]|one|two|three|four)\s*days?\s*(a|per|each)\s*week\s*(in|at|from)\s*(our|the|your)?\s*([a-z]+\s+){0,3}(office|site|hq)\b")]
    private static partial Regex DaysAtOffice();

    /// <summary>"You'll need to be on site 3 days a week": the site first, then its days.</summary>
    [GeneratedRegex(@"\bon[ -]?site\s*(?:for\s*)?(?<n>[1-4]|one|two|three|four)\s*days?\s*(a|per|each)\s*week\b")]
    private static partial Regex OnSiteDays();

    /// <summary>"1 day per week to Heathrow": days travelling to a named site.</summary>
    [GeneratedRegex(@"\b(?<n>[1-4]|one|two|three|four)\s*days?\s*(a|per|each)\s*week\s*(?:to|into)\s+(?:our |the )?(?!work\b|be\b|support\b|focus\b|help\b|start\b|develop\b|learn\b|study\b)[a-z]{3,}")]
    private static partial Regex DaysToSite();

    /// <summary>
    /// A level naming this role: at the start of a line (a title) or after "a", "an", "as", "is" or "this", and before
    /// a singular job word. "Mentor junior developers" or "report to the Lead Engineer" name other people.
    /// </summary>
    [GeneratedRegex(@"(?:^|\b(?:a|an|as|is|this)\s+)(?<level>junior|graduate|trainee|apprentice|entry[- ]level|mid[- ]?level|intermediate|senior|lead|principal),?\s+(?:[\w#.+/&-]+,?\s+){0,3}?(?:developer|engineer|analyst|tester|consultant|architect|scientist|administrator|designer|programmer|technician|specialist|role|position|opportunity)\b", RegexOptions.Multiline)]
    private static partial Regex RoleLevel();

    /// <summary>"Level: mid-senior", "Experience level: Senior": the advert labels it (the first level named counts).</summary>
    [GeneratedRegex(@"\b(?:experience level|seniority|level)\s*:\s*(?<level>junior|graduate|entry[- ]level|mid[- ]?level|mid|intermediate|senior|lead|principal)\b")]
    private static partial Regex LevelLabel();

    [GeneratedRegex(@"\bgraduate (scheme|programme|program)\b")]
    private static partial Regex GraduateScheme();

    /// <summary>"5+ years of commercial experience", "two or more years of professional C++", "1.5 years' experience".</summary>
    [GeneratedRegex(@"\b(?<n>\d{1,2}(?:\.\d)?|one|two|three|four|five|six|seven|eight|nine|ten)\s*\+?\s*(?:-\s*(?<to>\d{1,2})\s*)?(?:or more\s+)?(?:years?|yrs?)'?\s*(?:of\s+)?(?:(?:[a-z-]+\s+){0,3}?experience\b|(?:commercial|professional|industry|hands-on)\b)")]
    private static partial Regex YearsOfExperience();
}
