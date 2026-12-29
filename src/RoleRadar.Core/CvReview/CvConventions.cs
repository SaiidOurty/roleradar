using System.Text.RegularExpressions;

namespace RoleRadar.Core;

/// <summary>
/// The readability and UK-convention checks on a CV (round 3, CV2). Each says what it found in this CV, why it matters
/// and where the rule comes from. Only what the text shows is judged: a date that can't be read is left out, not guessed.
/// </summary>
public static partial class CvConventions
{
    /// <summary>About two pages of A4: the UK norm. Above this many words, a CV whose page count isn't known is long.</summary>
    public const int MaxPages = 2, MaxWords = 900;

    /// <summary>A gap between jobs longer than this many months is worth a line explaining it.</summary>
    public const int GapMonths = 6;

    /// <summary>A job's date line is at most this many words; longer lines are sentences, not dates.</summary>
    private const int MaxDateLineWords = 12;

    /// <summary>The most unread dates quoted back, so a CV full of them gets a short note.</summary>
    private const int UnreadShown = 3;

    /// <summary>Stock phrases that say nothing a reader can check. Kept short and plain.</summary>
    public static readonly IReadOnlyList<string> Cliches =
    [
        "team player", "hard-working", "hardworking", "hard working", "results-driven", "results driven", "self-starter", "self starter",
        "go-getter", "think outside the box", "detail-oriented", "detail oriented", "proven track record", "passionate about",
        "excellent communication skills", "works well under pressure", "work well under pressure", "dynamic individual", "synergy",
    ];

    public static IReadOnlyList<CvCheck> Check(CvReading cv, DateOnly today)
    {
        var text = string.Join('\n', cv.Lines);
        var jobLines = cv.Section(CvSectionKind.Experience)?.Lines ?? cv.Lines;
        var jobs = CvDates.In(jobLines, today);
        // A job's date line, not a bullet: short and unmarked, so "Cut costs in 2021 - saving £50k" isn't taken for a date.
        var unread = CvDates.Unread(jobLines.Where(l => !CvEvidence.HasBulletMark(l) && Words(l) <= MaxDateLineWords), today);
        return
        [
            TextReadable(cv),
            OneColumn(cv),
            StandardHeadings(cv),
            DatesConsistent(jobs, unread),
            ContactInBody(cv),
            Length(cv),
            PersonalDetails(cv, text),
            LinkedIn(text),
            NewestFirst(jobs),
            Gaps(jobs),
            SinceLastJob(jobs, today),
            NoCliches(text),
            CvSpelling.Check(cv, today),
        ];
    }

    private static CvCheck TextReadable(CvReading cv) => cv.Warnings.Contains(CvWarning.ImageOnly)
        ? new("text", CvPart.Readable, CvCheckStatus.Fix, "The text can be read",
            "Almost no text came out: it looks like a scan or a picture.",
            "Toptal warns that a PDF should be text-based: a parser reads text, so a scan reaches a recruiter's search empty.", CvSource.ResumeParsing)
        : new("text", CvPart.Readable, CvCheckStatus.Pass, "The text can be read",
            $"{cv.Words:N0} words came out.", "Toptal warns that a PDF should be text-based, without graphics or layered formatting.", CvSource.ResumeParsing);

    private static CvCheck OneColumn(CvReading cv) => new("columns", CvPart.Readable,
        cv.Warnings.Contains(CvWarning.Columns) ? CvCheckStatus.Fix : CvCheckStatus.Pass, "One column",
        cv.Warnings.Contains(CvWarning.Columns) ? "Text sits side by side on many lines (columns, a sidebar or a table)." : "The text reads in one column.",
        "In the Ladders eye-tracking study, multiple columns and cluttered layouts made CVs do worse with recruiters.",
        CvSource.Ladders);

    private static CvCheck StandardHeadings(CvReading cv)
    {
        CvSectionKind[] wanted = [CvSectionKind.Experience, CvSectionKind.Education, CvSectionKind.Skills];
        var missing = wanted.Where(k => cv.Section(k) is null).Select(k => k.ToString()).ToList();
        return new("headings", CvPart.Readable, missing.Count == 0 ? CvCheckStatus.Pass : CvCheckStatus.Fix, "Standard headings",
            missing.Count == 0 ? "Experience, Education and Skills headings were found."
                : $"No heading read as {string.Join(" or ", missing)}. Use plain wording such as \"Work experience\", \"Education\" and \"Skills\".",
            "The National Careers Service notes that applicant tracking software looks for standard section headings.", CvSource.NationalCareersService);
    }

    /// <summary>
    /// Whether the job dates are written one way (round 4, PR 09): only job dates count, not degree years, and May, June
    /// and July fit either style. A date that looks like one but can't be read is quoted back, not guessed.
    /// </summary>
    private static CvCheck DatesConsistent(IReadOnlyList<CvDateRange> ranges, IReadOnlyList<string> unread)
    {
        const string why = "Recruiters skimmed a CV for about 7.4 seconds at first (Ladders); dates written one way are quicker to follow.";
        var unreadNote = unread.Count == 0 ? ""
            : $" We couldn't read {(unread.Count == 1 ? "this date" : "these dates")}: {string.Join("; ", unread.Take(UnreadShown).Select(u => $"\"{u}\""))}{(unread.Count > UnreadShown ? $" and {unread.Count - UnreadShown} more" : "")}. Write {(unread.Count == 1 ? "it" : "them")} like \"Sep 2021 – Present\".";
        if (ranges.Count == 0)
            return new("dates", CvPart.Readable, CvCheckStatus.Note, "Dates in one format",
                "No job dates like \"Jan 2020 – Present\" were found." + unreadNote, why, CvSource.Ladders);
        var styles = CvDates.Consistent(ranges);
        return new("dates", CvPart.Readable, styles.Count == 1 ? CvCheckStatus.Pass : CvCheckStatus.Fix, "Dates in one format",
            (styles.Count == 1 ? (ranges.Count == 1 ? $"The one job date is written as {styles[0]}." : $"All {ranges.Count} job dates are written as {styles[0]}.")
                : $"Job dates are written {styles.Count} ways: {string.Join(", ", styles)}.") + unreadNote,
            why, CvSource.Ladders);
    }

    private static CvCheck ContactInBody(CvReading cv)
    {
        var missing = cv.Warnings.Contains(CvWarning.NoContactInText);
        var header = cv.Warnings.Contains(CvWarning.HeaderOrFooter);
        return new("contact", CvPart.Readable, missing || header ? CvCheckStatus.Fix : CvCheckStatus.Pass, "Contact details in the main text",
            missing ? "No email address or phone number was found in the text."
                : header ? "Text repeats at the top or bottom of each page: if your contact details are there, move them into the main text."
                : "An email address or phone number is in the main text.",
            "Toptal says headers, footers, text boxes, tables and images often cause parsing problems.", CvSource.ResumeParsing);
    }

    private static CvCheck Length(CvReading cv)
    {
        var knownPages = cv.Kind == CvFileKind.Pdf;
        var tooLong = knownPages ? cv.Pages > MaxPages : cv.Words > MaxWords;
        return new("length", CvPart.UkConventions, tooLong ? CvCheckStatus.Fix : CvCheckStatus.Pass, "About two pages",
            knownPages ? $"{cv.Pages} {(cv.Pages == 1 ? "page" : "pages")}, {cv.Words:N0} words." : $"{cv.Words:N0} words (about {MaxWords:N0} fill two pages).",
            "The National Careers Service says to keep a CV to 2 pages or fewer.", CvSource.NationalCareersService);
    }

    private static CvCheck PersonalDetails(CvReading cv, string text)
    {
        var found = new List<string>();
        if (cv.FirstPageImages is > 0) found.Add("a picture on the first page (if it's a photo of you)");
        if (DateOfBirth().IsMatch(text)) found.Add("a date of birth");
        if (Age().IsMatch(text)) found.Add("your age");
        if (Marital().IsMatch(text)) found.Add("marital status");
        if (Nationality().IsMatch(text)) found.Add("nationality");
        return new("personal", CvPart.UkConventions, found.Count == 0 ? CvCheckStatus.Pass : CvCheckStatus.Fix, "No photo or personal details",
            found.Count == 0 ? (cv.FirstPageImages is null ? "No date of birth, age, marital status or nationality found (pictures can't be seen in pasted text)." : "No photo, date of birth, age, marital status or nationality found.")
                : $"Found {string.Join(", ", found)}. Leave these out; say instead whether you have the right to work in the UK.",
            "The National Careers Service says not to include your age, date of birth, marital status or nationality; a photo shows some of the same things.",
            CvSource.NationalCareersService);
    }

    private static CvCheck LinkedIn(string text) => new("linkedin", CvPart.UkConventions,
        LinkedInUrl().IsMatch(text) ? CvCheckStatus.Pass : CvCheckStatus.Fix, "LinkedIn profile",
        LinkedInUrl().IsMatch(text) ? "A LinkedIn profile link is included." : "No linkedin.com/in/ link found.",
        "The National Careers Service suggests a link to your work network profile, such as LinkedIn, with your contact details.", CvSource.NationalCareersService);

    private static CvCheck NewestFirst(IReadOnlyList<CvDateRange> jobs)
    {
        if (jobs.Count < 2)
            return new("order", CvPart.UkConventions, CvCheckStatus.Note, "Newest job first", "Fewer than two dated jobs were found, so the order can't be checked.",
                "The National Careers Service says to put your most recent experience first.", CvSource.NationalCareersService);
        // By end date (Present is newest), then start date; jobs that overlap can come in either order (round 4, PR 09).
        var newestFirst = jobs.Zip(jobs.Skip(1)).All(p => Overlap(p.First, p.Second) || CvDates.Recency(p.First).CompareTo(CvDates.Recency(p.Second)) >= 0);
        return new("order", CvPart.UkConventions, newestFirst ? CvCheckStatus.Pass : CvCheckStatus.Fix, "Newest job first",
            newestFirst ? $"{jobs.Count} dated jobs, newest first." : "The jobs aren't in order from newest to oldest.",
            "The National Careers Service says to put your most recent experience first.", CvSource.NationalCareersService);
    }

    private static CvCheck Gaps(IReadOnlyList<CvDateRange> jobs)
    {
        var ordered = jobs.OrderBy(j => j.Start).ToList();
        var gaps = new List<string>();
        var coveredTo = ordered.FirstOrDefault()?.End ?? default;
        foreach (var job in ordered.Skip(1))
        {
            if (MonthsBetween(coveredTo, job.Start) > GapMonths) gaps.Add($"{coveredTo:MMM yyyy} to {job.Start:MMM yyyy}");
            if (job.End > coveredTo) coveredTo = job.End;
        }
        if (jobs.Count < 2)
            return new("gaps", CvPart.UkConventions, CvCheckStatus.Note, "Gaps explained", "Fewer than two dated jobs were found, so gaps can't be checked.",
                "Gaps are normal (the National Careers Service says so), and a line on what you did answers the question before it's asked.", CvSource.NationalCareersService);
        return new("gaps", CvPart.UkConventions, gaps.Count == 0 ? CvCheckStatus.Pass : CvCheckStatus.Note, "Gaps explained",
            gaps.Count == 0 ? $"No gap over {GapMonths} months between jobs." : $"A gap over {GapMonths} months: {string.Join("; ", gaps)}. If it isn't explained, add a line saying what you did.",
            "Gaps are normal (the National Careers Service says so), and a line on what you did answers the question before it's asked.", CvSource.NationalCareersService);
    }

    /// <summary>
    /// How long since the latest job ended (round 4, PR 09). Never marked: over <see cref="GapMonths"/> months, a kind
    /// suggestion to say what you've done since, because a recruiter will wonder.
    /// </summary>
    private static CvCheck SinceLastJob(IReadOnlyList<CvDateRange> jobs, DateOnly today)
    {
        const string why = "Time out of work is normal (the National Careers Service says so), and a line on what you did answers the question before it's asked.";
        if (jobs.Count == 0)
            return new("since", CvPart.UkConventions, CvCheckStatus.Note, "Since your last job", "No dated jobs were found.", why, CvSource.NationalCareersService);
        var latest = jobs.MaxBy(CvDates.Recency)!;
        if (latest.Ongoing)
            return new("since", CvPart.UkConventions, CvCheckStatus.Note, "Since your last job", "Your latest job is ongoing.", why, CvSource.NationalCareersService);
        var months = (today.Year - latest.End.Year) * 12 + today.Month - latest.End.Month;
        return new("since", CvPart.UkConventions, CvCheckStatus.Note, "Since your last job",
            months > GapMonths
                ? $"Your latest job ended in {latest.End:MMM yyyy}, {months} months ago. If you've been studying, building something, caring for someone or taking a break, a line saying so helps."
                : $"Your latest job ended in {latest.End:MMM yyyy}.",
            why, CvSource.NationalCareersService);
    }

    private static bool Overlap(CvDateRange a, CvDateRange b) => a.Start <= b.End && b.Start <= a.End;

    private static int Words(string line) => line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    private static CvCheck NoCliches(string text)
    {
        var lower = text.ToLowerInvariant();
        var found = Cliches.Where(c => lower.Contains(c, StringComparison.Ordinal)).ToList();
        return new("cliches", CvPart.UkConventions, found.Count == 0 ? CvCheckStatus.Pass : CvCheckStatus.Fix, "No stock phrases",
            found.Count == 0 ? "None of the usual stock phrases found." : $"Found: {string.Join(", ", found.Select(f => $"\"{f}\""))}. Swap each for something you did that shows it.",
            "In the Ladders study, bulleted accomplishments did well; a stock phrase is a claim anyone could make.", CvSource.Ladders);
    }

    private static int MonthsBetween(DateOnly from, DateOnly to) => (to.Year - from.Year) * 12 + to.Month - from.Month - 1;

    [GeneratedRegex(@"\bdate of birth\b|\bd\.?o\.?b\.?\s*[:\-]|\bborn (on|in)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DateOfBirth();

    [GeneratedRegex(@"\bage\s*[:\-]\s*\d{2}\b|\b\d{2} years old\b", RegexOptions.IgnoreCase)]
    private static partial Regex Age();

    [GeneratedRegex(@"\bmarital status\b|\bmarried\b|\bdivorced\b|\bwidowed\b", RegexOptions.IgnoreCase)]
    private static partial Regex Marital();

    [GeneratedRegex(@"\bnationality\s*[:\-]", RegexOptions.IgnoreCase)]
    private static partial Regex Nationality();

    [GeneratedRegex(@"linkedin\.com/in/", RegexOptions.IgnoreCase)]
    private static partial Regex LinkedInUrl();
}
