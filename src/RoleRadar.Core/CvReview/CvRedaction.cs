using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// Takes personal details out of CV bullets before the optional AI rewrite sends them anywhere (round 3, CV6): the
/// name, contact details, links, postcodes, dates of birth, dates and employers, each swapped for a plain marker. What
/// it can't recognise it leaves, which is why the person sees exactly what will be sent before agreeing.
/// </summary>
public static partial class CvRedaction
{
    public const string Name = "[name]", Email = "[email]", Phone = "[phone]", Link = "[link]", Postcode = "[postcode]",
        Date = "[date]", Employer = "[employer]";

    /// <summary>The bullets as they'd be sent, in order.</summary>
    public static IReadOnlyList<string> Bullets(CvReading cv, DateOnly today)
    {
        var employers = Employers(cv, today);
        var names = NameWords(cv);
        return CvEvidence.Jobs(cv, today).SelectMany(j => j.Bullets).Select(b => Redact(b, names, employers)).ToList();
    }

    public static string Redact(string text, IReadOnlyCollection<string> nameWords, IReadOnlyCollection<string> employers)
    {
        text = EmailRx().Replace(text, Email);
        text = UrlRx().Replace(text, Link);
        text = PhoneRx().Replace(text, Phone);
        text = PostcodeRx().Replace(text, Postcode);
        text = BirthRx().Replace(text, Date);
        text = DateRx().Replace(text, Date);
        foreach (var employer in employers.OrderByDescending(e => e.Length))
            text = Regex.Replace(text, $@"\b{Regex.Escape(employer)}\b", Employer, RegexOptions.IgnoreCase);
        foreach (var word in nameWords)
            text = Regex.Replace(text, $@"\b{Regex.Escape(word)}\b", Name, RegexOptions.IgnoreCase);
        return text;
    }

    /// <summary>
    /// The employers on the job lines: on a line with a period ("Engineer, Example Retail Ltd, Jan 2022 – Present"),
    /// every comma- or "at"-separated part after the first (the title) that isn't the date.
    /// </summary>
    public static IReadOnlyList<string> Employers(CvReading cv, DateOnly today) =>
        (cv.Section(CvSectionKind.Experience)?.Lines ?? [])
            .Where(l => CvDates.In([l], today).Count > 0)
            // Every date form the date checks read ("Sep 21 – Present" too), then any left in the older pattern.
            .SelectMany(l => PartSplit().Split(DateRx().Replace(CvDates.In([l], today).Aggregate(l, (s, r) => s.Replace(r.Text, "")), "")).Skip(1))
            .Select(p => p.Trim(' ', '-', '–', '—', '|', '(', ')'))
            .Where(p => p.Length >= 2 && p.Any(char.IsLetter) && !OpenEnd().IsMatch(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>The name: the first short line at the top that isn't contact details, as words of two letters or more.</summary>
    public static IReadOnlyList<string> NameWords(CvReading cv) =>
        (cv.Section(CvSectionKind.Top)?.Lines ?? []).Take(2)
            .FirstOrDefault(l => !EmailRx().IsMatch(l) && !PhoneRx().IsMatch(l) && l.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length is >= 1 and <= 4)?
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 2 && w.All(c => char.IsLetter(c) || c is '-' or '\''))
            .ToList() ?? [];

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+")]
    private static partial Regex EmailRx();

    [GeneratedRegex(@"\bhttps?://\S+|\bwww\.\S+|\b(linkedin|github)\.com/\S*", RegexOptions.IgnoreCase)]
    private static partial Regex UrlRx();

    [GeneratedRegex(@"(\+44\s?|\b0)\d{2,4}[\s-]?\d{3,4}[\s-]?\d{3,4}\b")]
    private static partial Regex PhoneRx();

    [GeneratedRegex(@"\b[A-Z]{1,2}\d[A-Z\d]?\s*\d[A-Z]{2}\b", RegexOptions.IgnoreCase)]
    private static partial Regex PostcodeRx();

    [GeneratedRegex(@"\b\d{1,2}[/.-]\d{1,2}[/.-](19|20)\d{2}\b")]
    private static partial Regex BirthRx();

    [GeneratedRegex(@"\b((jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\.?\s+)?(19|20)\d{2}(\s*(-|–|—|to)\s*(((jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\.?\s+)?(19|20)\d{2}|present|current|now|date))?", RegexOptions.IgnoreCase)]
    private static partial Regex DateRx();

    [GeneratedRegex(@",|\s+at\s+|\s+[|–—-]\s+")]
    private static partial Regex PartSplit();

    [GeneratedRegex(@"^(present|current|now|today|date)$", RegexOptions.IgnoreCase)]
    private static partial Regex OpenEnd();
}
