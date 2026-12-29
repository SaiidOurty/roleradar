using RoleRadar.Core;

namespace RoleRadar.Web;

/// <summary>
/// The questions shown on /cv and given to search engines as FAQPage structured data (round 4, PR 15): one list, so the
/// page and its markup can't differ. Answers must stay true to the page, the methodology and the privacy policy.
/// </summary>
public static class CvFaq
{
    public static readonly IReadOnlyList<FaqEntry> All =
    [
        new("Is this CV checker free?",
            "Yes. There's no sign-up, no account and no limit on how often you check."),
        new("Is my CV uploaded or stored?",
            "Your file stays on your device: your browser reads the text out of it and sends only that text, which is checked " +
            "while you wait and isn't stored or logged. This browser keeps only the jobs you aimed for and your last grade, " +
            "and you can forget them."),
        new("Is the grade an ATS score?",
            "No. Employers use many different applicant tracking systems, and none gives a score anyone outside can see. The " +
            "grade comes from fixed rules, each listed with its source on the methodology page, and no AI scores your CV."),
        new("What does the grade mean?",
            $"A to E, from four parts: readable {CvGrading.Weights[CvPart.Readable]}, market match {CvGrading.Weights[CvPart.MarketMatch]}, " +
            $"evidence {CvGrading.Weights[CvPart.Evidence]} and UK conventions {CvGrading.Weights[CvPart.UkConventions]} points. " +
            "A part that can't be graded doesn't count either way. A very short CV, or one written for a different kind of job, " +
            "is capped, and text that doesn't read as a CV gets no grade."),
        new("Which files can it read?",
            "PDF and Word .docx files up to 5 MB, or text you paste. A scanned PDF is a picture with no text in it, so save " +
            "your CV from the program you wrote it in instead."),
    ];
}
