namespace RoleRadar.Core;

/// <summary>
/// Where a CV rule comes from: a name and a link, shown with each check (round 3, CV2). Each reason shown with a source
/// says only what that page says (checked 26 Dec 2026); anything added is worded as Role Radar's own reasoning.
/// </summary>
public sealed record CvSource(string Name, string Url)
{
    public static readonly CvSource NationalCareersService =
        new("National Careers Service: CV sections", "https://nationalcareers.service.gov.uk/careers-advice/cv-sections");

    public static readonly CvSource Ladders =
        new("HR Dive on the Ladders eye-tracking study (2018)", "https://www.hrdive.com/news/eye-tracking-study-shows-recruiters-look-at-resumes-for-74-seconds/541582/");

    public static readonly CvSource ResumeParsing =
        new("Toptal: getting a tech CV past automated screening", "https://www.toptal.com/resume/en-gb/career-center/from-ats-to-interview-ensuring-your-tech-cv-passes-automated-tech-screening");
}
