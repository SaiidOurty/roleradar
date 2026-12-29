namespace RoleRadar.Core;

/// <summary>
/// Whether a CV's text can fairly be graded (round 4, PR 03). Nonsense padded with skill names scored 100 before this:
/// each check passed on its own, because none asked whether the bullets were sentences. Rule-based, never AI.
/// </summary>
public static class CvSense
{
    /// <summary>
    /// Fewer words than this and the grade is capped at <see cref="ShortCap"/>. The round 4 brief suggested about 150, but
    /// its own good test CV has 124 words and should stay an A, so the line is lower.
    /// </summary>
    public const int MinWords = 100;

    /// <summary>The highest score a very short CV can get: the top of a C.</summary>
    public const int ShortCap = 69;

    /// <summary>At least this share of the sentences checked must have an ordinary linking word ("the", "and", "with").</summary>
    public const double EnglishShare = 0.5;

    /// <summary>Fewer sentences than this to look at, and the text isn't judged: there's too little to say.</summary>
    public const int MinSentences = 2;

    /// <summary>The words a line needs to be read as a sentence when the CV has no bullets.</summary>
    public const int SentenceWords = 5;

    /// <summary>What a limit means, in a sentence for the page and the report.</summary>
    public static string Explain(CvGradeLimit limit, int words) => limit switch
    {
        CvGradeLimit.NotACv => "We couldn't read this as a CV: most of the job bullets aren't sentences, so there's no grade. Write each achievement as a short sentence about what you did, then check again.",
        CvGradeLimit.TooShort => $"Only {words} words were read, under {MinWords}: too little for a recruiter to judge, so the grade is capped at {ShortCap}. Add a bullet or two about what you did in each job.",
        CvGradeLimit.DifferentJob => $"This CV is written for a different kind of job: under {CvMarket.DifferentJobScore} out of 100 for the skills these roles ask for, so the grade is capped at a D. If these are the jobs you want, show where you've used their skills.",
        _ => "",
    };

    public static CvGradeLimit Limit(CvReading cv, DateOnly today)
    {
        var sentences = Sentences(cv, today);
        if (sentences.Count >= MinSentences && (double)sentences.Count(s => CvClaims.LinkWords(s) > 0) / sentences.Count < EnglishShare)
            return CvGradeLimit.NotACv;
        return cv.Words < MinWords ? CvGradeLimit.TooShort : CvGradeLimit.None;
    }

    /// <summary>The job bullets; failing two of them, the longer lines outside the name block and the skills list.</summary>
    private static IReadOnlyList<string> Sentences(CvReading cv, DateOnly today)
    {
        var bullets = CvEvidence.Jobs(cv, today).SelectMany(j => j.Bullets).ToList();
        if (bullets.Count >= MinSentences) return bullets;
        return cv.Sections.Where(s => s.Kind is not (CvSectionKind.Top or CvSectionKind.Skills))
            .SelectMany(s => s.Lines)
            .Where(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= SentenceWords)
            .ToList();
    }
}
