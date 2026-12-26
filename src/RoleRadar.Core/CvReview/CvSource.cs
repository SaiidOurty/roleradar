namespace RoleRadar.Core;

/// <summary>Where a CV rule comes from: a name and a link, shown with each check (round 3, CV2).</summary>
public sealed record CvSource(string Name, string Url)
{
    public static readonly CvSource NationalCareersService =
        new("National Careers Service: CV sections", "https://nationalcareers.service.gov.uk/careers-advice/cv-sections");

    public static readonly CvSource Ladders =
        new("Ladders eye-tracking study (2018)", "https://www.bu.edu/com/files/2018/10/TheLadders-EyeTracking-StudyC2.pdf");

    public static readonly CvSource ResumeParsing =
        new("How CV parsing works, and where it fails", "https://www.wikipedia.org/wiki/Resume_parsing");
}
