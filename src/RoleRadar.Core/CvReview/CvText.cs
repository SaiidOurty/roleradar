using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// Reads a CV's text the way a simple parser does (round 3, CV1). Text runs become lines from top to bottom and left to
/// right; lines fall under the nearest heading above them; and anything likely to come out wrong gets a warning. This
/// follows the method OpenResume describes (lines, then sections by heading, bold as a fallback), written afresh here:
/// its code is AGPL and Role Radar is MIT.
/// </summary>
public static partial class CvText
{
    /// <summary>The longest heading, in words: a longer line is text, whatever it says.</summary>
    public const int MaxHeadingWords = 5;

    /// <summary>A side-by-side gap, as a share of the page width (or at least <see cref="MinGapPoints"/>).</summary>
    public const double ColumnGapShare = 0.12;

    public const double MinGapPoints = 40;

    /// <summary>Lines with a second block of text beside the first, out of all lines, that mean columns or a table.</summary>
    public const double ColumnLineShare = 0.2;

    /// <summary>The fewest such lines that count: a few right-aligned dates are normal.</summary>
    public const int MinColumnLines = 5;

    /// <summary>Words in the block on the right that make it a column of text, not a date or a place beside a job title.</summary>
    public const int ColumnBlockWords = 5;

    /// <summary>A block this short with a date in it ("London | Jan 2020 – Present") is a job's details, not a column.</summary>
    public const int MaxDateWords = 8;

    /// <summary>The band at the top and bottom of each page where headers and footers sit, as a share of its height.</summary>
    public const double EdgeShare = 0.08;

    /// <summary>Fewer letters than this a page, in a PDF, means a scan or a picture.</summary>
    public const int MinLettersPerPage = 150;

    /// <summary>Heading wording and the section it names. Compared lower case, with "&amp;" as "and" and no punctuation.</summary>
    private static readonly Dictionary<string, CvSectionKind> Headings = new(StringComparer.Ordinal)
    {
        ["profile"] = CvSectionKind.Profile, ["personal profile"] = CvSectionKind.Profile, ["summary"] = CvSectionKind.Profile,
        ["professional summary"] = CvSectionKind.Profile, ["personal statement"] = CvSectionKind.Profile, ["about me"] = CvSectionKind.Profile,
        ["career summary"] = CvSectionKind.Profile, ["objective"] = CvSectionKind.Profile, ["career objective"] = CvSectionKind.Profile,
        ["professional profile"] = CvSectionKind.Profile,
        ["experience"] = CvSectionKind.Experience, ["work experience"] = CvSectionKind.Experience, ["professional experience"] = CvSectionKind.Experience,
        ["employment"] = CvSectionKind.Experience, ["employment history"] = CvSectionKind.Experience, ["work history"] = CvSectionKind.Experience,
        ["career history"] = CvSectionKind.Experience, ["relevant experience"] = CvSectionKind.Experience, ["experience and employment"] = CvSectionKind.Experience,
        ["career experience"] = CvSectionKind.Experience, ["professional background"] = CvSectionKind.Experience,
        ["skills"] = CvSectionKind.Skills, ["technical skills"] = CvSectionKind.Skills, ["key skills"] = CvSectionKind.Skills,
        ["core skills"] = CvSectionKind.Skills, ["skills summary"] = CvSectionKind.Skills, ["technologies"] = CvSectionKind.Skills,
        ["tech stack"] = CvSectionKind.Skills, ["core competencies"] = CvSectionKind.Skills, ["competencies"] = CvSectionKind.Skills,
        ["skills and technologies"] = CvSectionKind.Skills,
        ["education"] = CvSectionKind.Education, ["qualifications"] = CvSectionKind.Education, ["education and qualifications"] = CvSectionKind.Education,
        ["academic background"] = CvSectionKind.Education, ["education and training"] = CvSectionKind.Education,
        ["projects"] = CvSectionKind.Projects, ["personal projects"] = CvSectionKind.Projects, ["side projects"] = CvSectionKind.Projects,
        ["key projects"] = CvSectionKind.Projects, ["project"] = CvSectionKind.Projects,
        ["certifications"] = CvSectionKind.Certifications, ["certificates"] = CvSectionKind.Certifications, ["courses"] = CvSectionKind.Certifications,
        ["training"] = CvSectionKind.Certifications, ["licences and certifications"] = CvSectionKind.Certifications,
        ["interests"] = CvSectionKind.Other, ["hobbies"] = CvSectionKind.Other, ["hobbies and interests"] = CvSectionKind.Other,
        ["references"] = CvSectionKind.Other, ["achievements"] = CvSectionKind.Other, ["awards"] = CvSectionKind.Other,
        ["volunteering"] = CvSectionKind.Other, ["languages"] = CvSectionKind.Other, ["publications"] = CvSectionKind.Other,
        ["additional information"] = CvSectionKind.Other,
    };

    /// <summary>How many lines below a bold line, under Experience, a date or a bullet makes it a job title rather than a heading.</summary>
    public const int JobTitleLookahead = 2;

    /// <summary>One line as read: its text, its page and height on the page, whether it's all bold, and whether a block of text sits beside it.</summary>
    private sealed record Line(string Text, int Page, double Y, bool Bold, bool SideBySide)
    {
        /// <summary>Where the line starts, where its text starts after a bullet mark drawn on its own, and where it ends.</summary>
        public double Left { get; init; }
        public double TextLeft { get; init; }
        public double Right { get; init; }
        public double Height { get; init; }
        /// <summary>Where the last line joined into this one sits and ends, for whether the next line continues it.</summary>
        public double LastY { get; init; }
        public double LastRight { get; init; }
        /// <summary>Whether this is a bullet with a mark, or a line joined onto one.</summary>
        public bool InBullet { get; init; }
    }

    /// <summary>A line further below the last one than this many line heights starts a new paragraph, not a wrapped line.</summary>
    private const double WrapLineGap = 1.8;

    /// <summary>Points either way that still count as the same left edge.</summary>
    private const double SameEdge = 4;

    /// <summary>Share of the page's widest line a line must reach to have run to the right margin, i.e. wrapped.</summary>
    private const double FullLineShare = 0.9;

    /// <summary>Words a line without a mark needs before a wrapped next line is joined to it: a sentence, not a label.</summary>
    private const int MinWrappedWords = 4;

    public static CvReading Read(CvFile file)
    {
        var lines = Lines(file);
        var warnings = new List<CvWarning>();
        var letters = lines.Sum(l => l.Text.Count(char.IsLetter));
        var imageOnly = file.Kind == CvFileKind.Pdf && letters < MinLettersPerPage * Math.Max(1, file.Pages);
        if (imageOnly) warnings.Add(CvWarning.ImageOnly);
        var sideBySide = lines.Count(l => l.SideBySide);
        if (sideBySide >= MinColumnLines && sideBySide >= ColumnLineShare * lines.Count) warnings.Add(CvWarning.Columns);
        if (!imageOnly && HasHeaderOrFooter(file, lines)) warnings.Add(CvWarning.HeaderOrFooter);
        var text = string.Join('\n', lines.Select(l => l.Text));
        if (!imageOnly && !Email().IsMatch(text) && !Phone().IsMatch(text)) warnings.Add(CvWarning.NoContactInText);
        return new CvReading(file.Kind, file.Pages, lines.Select(l => l.Text).ToList(), Sections(lines), warnings, file.FirstPageImages);
    }

    /// <summary>The section a line names, when it's a heading: a known heading, or failing that a short bold line with no digits.</summary>
    public static CvSectionKind? HeadingKind(string line, bool bold = false)
    {
        var key = HeadingKey(line);
        if (key.Length == 0 || key.Split(' ').Length > MaxHeadingWords) return null;
        if (Headings.TryGetValue(key, out var kind)) return kind;
        return bold && key.Split(' ').Length <= 3 && !line.Any(char.IsDigit) && !Email().IsMatch(line) ? CvSectionKind.Other : null;
    }

    private static string HeadingKey(string line) =>
        Whitespace().Replace(NotLetter().Replace(line.ToLowerInvariant().Replace("&", " and "), " "), " ").Trim();

    /// <summary>Text runs into lines: per page, top to bottom; runs at about the same height are one line, left to right.</summary>
    private static List<Line> Lines(CvFile file)
    {
        var gap = Math.Max(MinGapPoints, file.PageWidth * ColumnGapShare);
        var result = new List<Line>();
        foreach (var page in file.Items.Where(i => !string.IsNullOrWhiteSpace(i.Text)).GroupBy(i => i.Page).OrderBy(g => g.Key))
        {
            var current = new List<CvTextItem>();
            foreach (var item in page.OrderBy(i => i.Y).ThenBy(i => i.X))
            {
                if (current.Count > 0 && Math.Abs(item.Y - current[0].Y) > Math.Max(2, 0.5 * Math.Max(item.Height, current[0].Height)))
                {
                    result.Add(ToLine(current, gap));
                    current = [];
                }
                current.Add(item);
            }
            if (current.Count > 0) result.Add(ToLine(current, gap));
        }
        return JoinWrappedBullets(JoinWrappedDates(result.Where(l => l.Text.Length > 0).ToList()));
    }

    /// <summary>
    /// A date range split over two lines ("… · Sep 2019 – Jun" then "2023") becomes one line, here where lines are built, so
    /// jobs, gaps, order and date styles all read the same period (round 4, PR 01). The rule is <see cref="CvDates.WrapsOnto"/>.
    /// </summary>
    private static List<Line> JoinWrappedDates(List<Line> lines)
    {
        var result = new List<Line>(lines.Count);
        foreach (var line in lines)
        {
            if (result.Count > 0 && CvDates.WrapsOnto(result[^1].Text, line.Text))
            {
                var above = result[^1];
                result[^1] = above with { Text = above.Text + " " + line.Text, Bold = above.Bold && line.Bold, SideBySide = above.SideBySide || line.SideBySide, LastY = line.LastY, Right = Math.Max(above.Right, line.Right), LastRight = line.LastRight };
            }
            else result.Add(line);
        }
        return result;
    }

    /// <summary>
    /// A bullet that wraps onto further lines becomes one line, so its number or verb is read whatever line it's on
    /// (round 4, PR 10). A line continues the one above when it's close below it on the same page, has no bullet mark, isn't
    /// a heading or a date, and either starts in lower case, starts where the bullet's text starts (indented past the mark),
    /// or, without marks, the line above ran to the right margin and this one starts at the same left edge.
    /// </summary>
    private static List<Line> JoinWrappedBullets(List<Line> lines)
    {
        var widest = lines.GroupBy(l => l.Page).ToDictionary(g => g.Key, g => g.Max(l => l.Right));
        var result = new List<Line>(lines.Count);
        foreach (var raw in lines)
        {
            var line = raw with { InBullet = CvEvidence.HasBulletMark(raw.Text) };
            if (result.Count > 0 && Continues(result[^1], line, widest[line.Page]))
            {
                var above = result[^1];
                result[^1] = above with { Text = above.Text + " " + line.Text, Right = Math.Max(above.Right, line.Right), LastY = line.Y, LastRight = line.LastRight };
            }
            else result.Add(line);
        }
        return result;
    }

    private static bool Continues(Line above, Line line, double widest)
    {
        // Lines with text side by side are columns, not a wrapped bullet, and the columns warning counts them.
        if (line.SideBySide || above.SideBySide) return false;
        if (line.Page != above.Page || line.InBullet || line.Y - above.LastY > WrapLineGap * Math.Max(1, Math.Max(line.Height, above.Height))) return false;
        if (IsLabel(above.Text) || IsLabel(line.Text) || Email().IsMatch(line.Text) || line.Text.Contains("://", StringComparison.Ordinal)) return false;
        var words = above.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (!above.InBullet && (words < MinWrappedWords || above.Bold)) return false;
        if (char.IsLower(line.Text[0])) return true;
        // Under a bullet mark drawn on its own, the wrapped line starts where the bullet's text does.
        if (above.InBullet && above.TextLeft > above.Left + 1 && Math.Abs(line.Left - above.TextLeft) <= SameEdge) return true;
        // Without marks: the line above ran to the right margin, and this one starts at the same left edge.
        return !above.InBullet && widest > 0 && above.LastRight >= FullLineShare * widest && Math.Abs(line.Left - above.Left) <= SameEdge
            && !above.Text.TrimEnd().EndsWith('.') && !line.Bold;
    }

    /// <summary>A heading, a job's date line or a line ending in a colon: never part of a wrapped bullet.</summary>
    private static bool IsLabel(string text) =>
        HeadingKind(text) is not null || CvDates.HasRange(text) || text.TrimEnd().EndsWith(':');

    private static Line ToLine(List<CvTextItem> items, double gap)
    {
        var ordered = items.OrderBy(i => i.X).ToList();
        // A block of text beside another: a wide gap, then several words that aren't a date or place on the same line.
        var sideBySide = false;
        for (var i = 1; i < ordered.Count && !sideBySide; i++)
        {
            if (ordered[i].X - (ordered[i - 1].X + ordered[i - 1].Width) < gap) continue;
            var right = string.Join(' ', ordered.Skip(i).Select(x => x.Text));
            var words = right.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            sideBySide = words >= ColumnBlockWords && !(words <= MaxDateWords && Dates().IsMatch(right));
        }
        var text = Whitespace().Replace(string.Join(' ', ordered.Select(i => i.Text)), " ").Trim();
        // A bullet mark drawn as its own run ("•", then the text): the text starts at the next run.
        var textLeft = ordered.Count > 1 && MarkOnly().IsMatch(ordered[0].Text) ? ordered[1].X : ordered[0].X;
        return new Line(text, ordered[0].Page, ordered.Min(i => i.Y), ordered.All(i => i.Bold), sideBySide)
        {
            Left = ordered[0].X, TextLeft = textLeft, Right = ordered.Max(i => i.X + i.Width), Height = ordered.Max(i => i.Height),
            LastY = ordered.Min(i => i.Y), LastRight = ordered.Max(i => i.X + i.Width),
        };
    }

    /// <summary>The same text near the top or bottom edge of two or more pages; page numbers count as the same text.</summary>
    private static bool HasHeaderOrFooter(CvFile file, List<Line> lines)
    {
        if (file.Kind != CvFileKind.Pdf || file.Pages < 2 || file.PageHeight <= 0) return false;
        var edge = file.PageHeight * EdgeShare;
        return lines.Where(l => l.Y < edge || l.Y > file.PageHeight - edge)
            .GroupBy(l => Digits().Replace(l.Text.ToLowerInvariant(), "#"))
            .Any(g => g.Select(l => l.Page).Distinct().Count() >= 2);
    }

    private static List<CvSection> Sections(List<Line> lines)
    {
        var sections = new List<CvSection>();
        var heading = "";
        CvSectionKind kind = CvSectionKind.Top;
        var body = new List<string>();
        var sawKnown = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var known = Headings.ContainsKey(HeadingKey(line.Text));
            // A bold line is a heading only once a known one has been seen: above it, bold is the name. Under Experience, a
            // bold line with a job's dates or bullets just below is a job title, not a new section (round 4, PR 02).
            if (HeadingKind(line.Text, line.Bold) is { } next && (sawKnown || known)
                && (known || kind != CvSectionKind.Experience || !IsJobTitle(lines, i)))
            {
                sawKnown = true;
                if (body.Count > 0 || heading.Length > 0) sections.Add(new CvSection(heading, kind, body));
                heading = line.Text.TrimEnd(':', ' ');
                kind = next;
                body = [];
            }
            else body.Add(line.Text);
        }
        if (body.Count > 0 || heading.Length > 0) sections.Add(new CvSection(heading, kind, body));
        return sections;
    }

    /// <summary>A date range or a bullet within <see cref="JobTitleLookahead"/> lines below line <paramref name="index"/>.</summary>
    private static bool IsJobTitle(List<Line> lines, int index) =>
        lines.Skip(index + 1).Take(JobTitleLookahead).Any(l => CvDates.HasRange(l.Text) || CvEvidence.HasBulletMark(l.Text));

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    [GeneratedRegex(@"^\s*[•\-\*–·▪●◦]\s*$")]
    private static partial Regex MarkOnly();

    // UK numbers: 07xxx xxxxxx, 01xxx/02x landlines, or +44 forms, with spaces, dashes or brackets.
    [GeneratedRegex(@"(\+44\s?\(?0?\)?\s?|\b0)\d{2,4}[\s-]?\d{3,4}[\s-]?\d{3,4}\b")]
    private static partial Regex Phone();

    [GeneratedRegex(@"\b(19|20)\d{2}\b|\bpresent\b|\bcurrent\b|\b(jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*\b", RegexOptions.IgnoreCase)]
    private static partial Regex Dates();

    [GeneratedRegex(@"[^a-z ]")]
    private static partial Regex NotLetter();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
