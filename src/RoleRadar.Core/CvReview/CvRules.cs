namespace RoleRadar.Core;

/// <summary>
/// Every rule the CV check applies, in plain words, for /methodology#cv (round 3, CV7). A test keeps this list and the
/// checks in step: each check's code is listed once, with the source the check cites.
/// </summary>
public static class CvRules
{
    public static readonly IReadOnlyList<CvRule> All =
    [
        new("text", CvPart.Readable, "The text can be read", $"In a PDF, fewer than {CvText.MinLettersPerPage} letters a page means a scan or picture.", CvSource.ResumeParsing),
        new("columns", CvPart.Readable, "One column", "Text side by side on many lines (columns, a sidebar or a table). A right-aligned date beside a title doesn't count.", CvSource.Ladders),
        new("headings", CvPart.Readable, "Standard headings", "Headings read as Experience, Education and Skills.", CvSource.NationalCareersService),
        new("dates", CvPart.Readable, "Dates in one format", "Every job date written the same way (\"Jan 2020\", \"January 2020\", \"Jan 20\", \"01/2020\", \"01.2020\", \"01/20\" or \"2020\"); May, June and July fit either the short or the full style, and degree years don't count. A job date line that can't be read is quoted back, never guessed.", CvSource.Ladders),
        new("spelling", CvPart.Readable, "Check these words", $"A note (never marked) listing up to {CvSpelling.Shown} words that aren't in a British English word list (SCOWL en_GB-ise, size 60, 109,550 words). Skipped: the name and contact lines, capitalised words other than the first word of a bullet, skills, common tech words, links and words under 3 letters.", CvSource.NationalCareersService),
        new("contact", CvPart.Readable, "Contact details in the main text", "An email address or UK phone number in the text, not only in a header, footer or picture.", CvSource.ResumeParsing),
        new("market", CvPart.MarketMatch, "The skills this market asks for", $"The {CvMarket.TopSkills} skills most often called essential in live roles for the target, read from adverts, counting only roles whose adverts name a skill and leaving out another stack's language (C++ for .NET). Each skill weighs its share of those roles. Shown in the latest job counts {CvMarket.LatestJobCredit}, an earlier job {CvMarket.EarlierJobCredit}, only listed {CvMarket.ListedCredit}. A skill in a sentence saying you lack it or are learning it earns nothing, and a bullet of {CvClaims.KeywordListSkills} or more skills with hardly any other words counts as listed. Azure DevOps counts as CI/CD, not Azure, and using an AI coding assistant isn't AI / LLM work. Not graded under {CvMarket.MinRoles} roles naming a skill. Under {CvMarket.DifferentJobScore} out of 100 the CV is written for a different kind of job and the grade is capped at a D.", CvSource.NationalCareersService),
        new("verbs", CvPart.Evidence, "Bullets start with what you did", $"At least {CvEvidence.VerbShare:P0} of job bullets start with an action from a list of 128 verbs in any form (\"Manage\", \"Managed\", \"Managing\"), not \"Worked on\" or \"Helped\". A bullet that wraps onto more lines counts once.", CvSource.Ladders),
        new("numbers", CvPart.Evidence, "Numbers show the result", $"At least {CvEvidence.NumberShare:P0} of job bullets have a number, %, or £. Years, versions (\"C# 12\", \".NET 8\", \"Windows 11\") and names with digits (\"S3\", \"EC2\") don't count.", CvSource.Ladders),
        new("duties", CvPart.Evidence, "Results, not duties", "No bullets like \"responsible for\", \"duties included\" or \"tasked with\".", CvSource.Ladders),
        new("recent", CvPart.Evidence, "Most detail on your latest job", "The most recent dated job has at least as many bullets as any older one.", CvSource.Ladders),
        new("length", CvPart.UkConventions, "About two pages", $"At most {CvConventions.MaxPages} pages for a PDF, or about {CvConventions.MaxWords:N0} words otherwise.", CvSource.NationalCareersService),
        new("personal", CvPart.UkConventions, "No photo or personal details", "No picture on page 1, date of birth, age, marital status or nationality.", CvSource.NationalCareersService),
        new("linkedin", CvPart.UkConventions, "LinkedIn profile", "A linkedin.com/in/ link.", CvSource.NationalCareersService),
        new("order", CvPart.UkConventions, "Newest job first", "Dated jobs run from newest to oldest: by end date (Present is newest), then start date. Jobs that overlap can come in either order.", CvSource.NationalCareersService),
        new("gaps", CvPart.UkConventions, "Gaps explained", $"A note (not a fix) for gaps over {CvConventions.GapMonths} months between jobs; overlapping jobs leave no gap.", CvSource.NationalCareersService),
        new("since", CvPart.UkConventions, "Since your last job", $"A note (never marked) when the latest job ended over {CvConventions.GapMonths} months ago, suggesting a line on what you've done since.", CvSource.NationalCareersService),
        new("cliches", CvPart.UkConventions, "No stock phrases", $"None of {CvConventions.Cliches.Count} stock phrases such as \"team player\" or \"proven track record\".", CvSource.Ladders),
    ];
}
