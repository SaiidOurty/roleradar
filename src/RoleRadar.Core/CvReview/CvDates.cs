using System.Globalization;
using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// Reads the periods written on a CV, for the date checks (round 3, CV2; round 4, PR 09). Nothing is guessed: a date that
/// can't be read is left out of the checks, and <see cref="Unread"/> says which lines looked like one.
/// </summary>
public static partial class CvDates
{
    private static readonly string[] Months = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    /// <summary>Month names that are as short in full as abbreviated, so they fit either style.</summary>
    private static readonly string[] EitherStyle = ["may", "june", "july"];

    /// <summary>The word style that fits either way: <see cref="Consistent"/> counts it as whichever the others use.</summary>
    public const string EitherWord = "Mon/Month";

    /// <summary>Every period in the lines, in the order written.</summary>
    public static IReadOnlyList<CvDateRange> In(IEnumerable<string> lines, DateOnly today)
    {
        var result = new List<CvDateRange>();
        foreach (var line in lines)
        {
            var found = new List<(int At, int Length, CvDateRange Range)>();
            foreach (Match m in Range().Matches(line))
                if (Read(m.Groups["from"].Value, m.Groups["to"].Value, m.Value, today) is { } range) found.Add((m.Index, m.Length, range));
            // "Jan – Dec 2022": the first month takes the year of the second, or the year before when it comes later.
            foreach (Match m in MonthSpan().Matches(line))
            {
                if (found.Any(f => m.Index < f.At + f.Length && f.At < m.Index + m.Length)) continue;
                if (Point(m.Groups["to"].Value, start: false, today) is not { } to) continue;
                var month = MonthOf(m.Groups["fm"].Value);
                if (month == 0) continue;
                var from = new DateOnly(month > to.Date.Month ? to.Date.Year - 1 : to.Date.Year, month, 1);
                var fromStyle = WordStyle(m.Groups["fm"].Value) + YearStyle(to.Style);
                found.Add((m.Index, m.Length, new CvDateRange(from, to.Date, Join(fromStyle, to.Style), m.Value.Trim(), [fromStyle, to.Style], false)));
            }
            result.AddRange(found.OrderBy(f => f.At).Select(f => f.Range));
        }
        return result;
    }

    /// <summary>
    /// Lines that look like they hold a period (a month name, a month number or a year beside a dash) but where none could
    /// be read, as written, so the CV can say "We couldn't read this date" rather than skip it in silence (round 4, PR 09).
    /// </summary>
    public static IReadOnlyList<string> Unread(IEnumerable<string> lines, DateOnly today) =>
        lines.Select(l => l.Trim())
            .Where(l => l.Length > 0 && Looks().IsMatch(l) && In([l], today).Count == 0)
            .Distinct()
            .ToList();

    /// <summary>Whether a line holds a readable period ("Jan 2020 – Present"), whatever today is.</summary>
    public static bool HasRange(string line) => In([line], DateOnly.FromDateTime(DateTime.UtcNow)).Count > 0;

    /// <summary>
    /// Whether a period starts on one line and ends on the next, as when a long job title pushes "Sep 2019 – Jun" onto one
    /// line and "2023" onto the next (round 4, PR 01). Only a range that is completed across the break counts. When the dash
    /// starts the next line, that line must hold nothing but the rest of the date, so a bullet that starts "– 2021 …" is never
    /// pulled up into the line above.
    /// </summary>
    public static bool WrapsOnto(string line, string next)
    {
        line = line.TrimEnd();
        next = next.Trim();
        if (line.Length == 0 || next.Length == 0) return false;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var joined = line + " " + next;
        foreach (Match m in Range().Matches(joined))
        {
            var end = m.Index + m.Length;
            if (m.Index >= line.Length || end <= line.Length + 1 || Point(m.Groups["from"].Value, start: true, today) is null) continue;
            if (Separator().IsMatch(joined[m.Index..line.Length]) || end == joined.Length) return true;
        }
        return false;
    }

    /// <summary>
    /// How recent a job is, for putting jobs in order and finding the latest (round 4, PR 09): an ongoing job is newest,
    /// then the one that ended last, then the one that started last.
    /// </summary>
    public static (bool Ongoing, DateOnly End, DateOnly Start) Recency(CvDateRange range) => (range.Ongoing, range.End, range.Start);

    /// <summary>
    /// The different ways the dates are written, with May, June and July counted as whichever style the others use
    /// (round 4, PR 09): "May 2023" beside "September 2021" is one style, not two.
    /// </summary>
    public static IReadOnlyList<string> Consistent(IEnumerable<CvDateRange> ranges)
    {
        var styles = ranges.SelectMany(r => r.Styles).Distinct().ToList();
        foreach (var either in styles.Where(s => s.StartsWith(EitherWord, StringComparison.Ordinal)).ToList())
        {
            var year = YearStyle(either);
            if (styles.Any(o => o == "Mon" + year || o == "Month" + year)) styles.Remove(either);
            else styles[styles.IndexOf(either)] = "Month" + year;   // only May, June or July: as written in full
        }
        return styles.Distinct().ToList();
    }

    private static CvDateRange? Read(string fromText, string toText, string text, DateOnly today)
    {
        if (Point(fromText, start: true, today) is not { } from) return null;
        var open = OpenEnd().IsMatch(toText.Trim());
        var to = open ? null : Point(toText, start: false, today);
        if (!open && to is null) return null;
        var end = open ? new DateOnly(today.Year, today.Month, 1) : to!.Value.Date;
        if (end < from.Date) return null;
        string[] styles = open ? [from.Style] : [from.Style, to!.Value.Style];
        return new CvDateRange(from.Date, end, open ? from.Style : Join(from.Style, to!.Value.Style), text.Trim(), styles, open);
    }

    /// <summary>One written date: the first (or, for an end, last) month it means, and how it was written.</summary>
    private static (DateOnly Date, string Style)? Point(string text, bool start, DateOnly today)
    {
        text = text.Trim().ToLowerInvariant();
        if (MonthYear().Match(text) is { Success: true } my)
        {
            var month = MonthOf(my.Groups["month"].Value);
            if (month == 0) return null;
            var (year, yearStyle) = Year(my.Groups["year"].Value, today);
            return (new DateOnly(year, month, 1), WordStyle(my.Groups["month"].Value) + " " + yearStyle);
        }
        if (Numeric().Match(text) is { Success: true } n)
        {
            var month = int.Parse(n.Groups["month"].Value, CultureInfo.InvariantCulture);
            if (month is < 1 or > 12) return null;
            var (year, yearStyle) = Year(n.Groups["year"].Value, today);
            return (new DateOnly(year, month, 1), "mm" + n.Groups["sep"].Value + yearStyle);
        }
        if (YearOnly().Match(text) is { Success: true } y)
            return (new DateOnly(int.Parse(y.Value, CultureInfo.InvariantCulture), start ? 1 : 12, 1), "yyyy");
        return null;
    }

    /// <summary>A four-digit year, or a two-digit one ("21", "'21") read as this century unless that is in the future.</summary>
    private static (int Year, string Style) Year(string text, DateOnly today)
    {
        var digits = text.TrimStart('\'', '’');
        var value = int.Parse(digits, CultureInfo.InvariantCulture);
        if (digits.Length == 4) return (value, "yyyy");
        var year = 2000 + value;
        return (year > today.Year ? year - 100 : year, text.Length > digits.Length ? "'yy" : "yy");
    }

    private static int MonthOf(string word) =>
        Array.FindIndex(Months, m => word.TrimEnd('.').ToLowerInvariant().StartsWith(m, StringComparison.Ordinal)) + 1;

    /// <summary>"Mon" for a short month ("Sep"), "Month" for a full one ("September"), "Mon/Month" for May, June and July.</summary>
    private static string WordStyle(string word)
    {
        word = word.TrimEnd('.').ToLowerInvariant();
        return EitherStyle.Contains(word) ? EitherWord : word.Length <= 4 ? "Mon" : "Month";
    }

    /// <summary>The year part of a word style, with its space: " yyyy" from "Mon yyyy".</summary>
    private static string YearStyle(string style) => style[style.IndexOf(' ')..];

    private static string Join(string from, string to) => from == to ? from : $"{from} and {to}";

    private const string MonthWord =
        @"(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)\.?";

    /// <summary>A month and year ("Sep 2021", "Sep 21", "Sep '21"), a month number and year ("09/2021", "09.2021", "09/21"), or a year.</summary>
    private const string DatePattern =
        @"(?:\b" + MonthWord + @"\s+(?:(?:19|20)\d{2}\b|['’]?\d{2}\b)|\b\d{1,2}[/.](?:19|20)\d{2}\b|\b\d{1,2}/\d{2}\b|\b(?:19|20)\d{2}\b)";

    private const string Dash = @"\s*(?:-|–|—|\bto\b|\buntil\b)\s*";

    [GeneratedRegex(@"(?<from>" + DatePattern + @")" + Dash + @"(?<to>" + DatePattern + @"|\bpresent\b|\bcurrent\b|\bnow\b|\btoday\b|\bdate\b|\bongoing\b)", RegexOptions.IgnoreCase)]
    private static partial Regex Range();

    [GeneratedRegex(@"\b(?<fm>" + MonthWord + @")" + Dash + @"(?<to>" + MonthWord + @"\s+(?:(?:19|20)\d{2}|['’]?\d{2})\b)", RegexOptions.IgnoreCase)]
    private static partial Regex MonthSpan();

    /// <summary>A month name, a month number with a year, or a year, beside a dash: the shape of a period, read or not.</summary>
    [GeneratedRegex(@"(?:\b" + MonthWord + @"(?![a-z])|\b\d{1,2}[/.\-]\d{2,4}\b|\b(?:19|20)\d{2}\b)[^\n]{0,12}?\s*(?:–|—|\s-\s|-\s|\s-)\s*\S|\S\s*(?:–|—|\s-\s)\s*[^\n]{0,4}?(?:\b" + MonthWord + @"(?![a-z])|\b(?:19|20)\d{2}\b)", RegexOptions.IgnoreCase)]
    private static partial Regex Looks();

    [GeneratedRegex(@"-|–|—|\bto\b|\buntil\b", RegexOptions.IgnoreCase)]
    private static partial Regex Separator();

    [GeneratedRegex(@"^(present|current|now|today|date|ongoing)$", RegexOptions.IgnoreCase)]
    private static partial Regex OpenEnd();

    [GeneratedRegex(@"^(?<month>[a-z]+)\.?\s+(?<year>(19|20)\d{2}|['’]?\d{2})$")]
    private static partial Regex MonthYear();

    [GeneratedRegex(@"^(?<month>\d{1,2})(?<sep>[/.])(?<year>(19|20)\d{2}|\d{2})$")]
    private static partial Regex Numeric();

    [GeneratedRegex(@"^(19|20)\d{2}$")]
    private static partial Regex YearOnly();
}
