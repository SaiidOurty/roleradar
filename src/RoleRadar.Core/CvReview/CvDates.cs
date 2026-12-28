using System.Globalization;
using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>Reads the periods written on a CV, for the date checks (round 3, CV2). Nothing is guessed: an unread date is skipped.</summary>
public static partial class CvDates
{
    private static readonly string[] Months = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    /// <summary>Every period in the lines, in the order written.</summary>
    public static IReadOnlyList<CvDateRange> In(IEnumerable<string> lines, DateOnly today)
    {
        var result = new List<CvDateRange>();
        foreach (var line in lines)
        {
            foreach (Match m in Range().Matches(line))
            {
                if (Point(m.Groups["from"].Value, start: true) is not { } from) continue;
                var toText = m.Groups["to"].Value;
                var open = OpenEnd().IsMatch(toText);
                DateOnly? to = open ? new DateOnly(today.Year, today.Month, 1) : Point(toText, start: false)?.Date;
                if (to is not { } end || end < from.Date) continue;
                var style = open ? from.Style : from.Style == Point(toText, false)?.Style ? from.Style : $"{from.Style} and {Point(toText, false)?.Style}";
                result.Add(new CvDateRange(from.Date, end, style, m.Value.Trim()));
            }
        }
        return result;
    }

    /// <summary>Whether a line holds a readable period ("Jan 2020 – Present"), whatever today is.</summary>
    public static bool HasRange(string line) =>
        Range().Matches(line).Any(m => Point(m.Groups["from"].Value, start: true) is not null);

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
        var joined = line + " " + next;
        foreach (Match m in Range().Matches(joined))
        {
            var end = m.Index + m.Length;
            if (m.Index >= line.Length || end <= line.Length + 1 || Point(m.Groups["from"].Value, start: true) is null) continue;
            if (Separator().IsMatch(joined[m.Index..line.Length]) || end == joined.Length) return true;
        }
        return false;
    }

    /// <summary>One written date: the first (or, for an end, last) month it means, and how it was written.</summary>
    private static (DateOnly Date, string Style)? Point(string text, bool start)
    {
        text = text.Trim().ToLowerInvariant();
        if (MonthYear().Match(text) is { Success: true } my)
        {
            var month = Array.FindIndex(Months, m => my.Groups["month"].Value.StartsWith(m, StringComparison.Ordinal)) + 1;
            var year = int.Parse(my.Groups["year"].Value, CultureInfo.InvariantCulture);
            if (month == 0) return null;
            return (new DateOnly(year, month, 1), my.Groups["month"].Value.Length <= 4 ? "Mon yyyy" : "Month yyyy");
        }
        if (Numeric().Match(text) is { Success: true } n)
        {
            var month = int.Parse(n.Groups["month"].Value, CultureInfo.InvariantCulture);
            if (month is < 1 or > 12) return null;
            return (new DateOnly(int.Parse(n.Groups["year"].Value, CultureInfo.InvariantCulture), month, 1), "mm/yyyy");
        }
        if (YearOnly().Match(text) is { Success: true } y)
            return (new DateOnly(int.Parse(y.Value, CultureInfo.InvariantCulture), start ? 1 : 12, 1), "yyyy");
        return null;
    }

    private const string DatePattern = @"(?:(?:jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\.?\s+(?:19|20)\d{2}|\d{1,2}/(?:19|20)\d{2}|(?:19|20)\d{2})";

    [GeneratedRegex(@"(?<from>" + DatePattern + @")\s*(?:-|–|—|to|until)\s*(?<to>" + DatePattern + @"|present|current|now|today|date)", RegexOptions.IgnoreCase)]
    private static partial Regex Range();

    [GeneratedRegex(@"-|–|—|\bto\b|\buntil\b", RegexOptions.IgnoreCase)]
    private static partial Regex Separator();

    [GeneratedRegex(@"^(present|current|now|today|date)$", RegexOptions.IgnoreCase)]
    private static partial Regex OpenEnd();

    [GeneratedRegex(@"^(?<month>[a-z]+)\.?\s+(?<year>(19|20)\d{2})$")]
    private static partial Regex MonthYear();

    [GeneratedRegex(@"^(?<month>\d{1,2})/(?<year>(19|20)\d{2})$")]
    private static partial Regex Numeric();

    [GeneratedRegex(@"^(19|20)\d{2}$")]
    private static partial Regex YearOnly();
}
