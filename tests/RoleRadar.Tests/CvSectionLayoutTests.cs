using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 02: the Experience section survives bold job titles and other heading wording.</summary>
public class CvSectionLayoutTests
{
    private static readonly DateOnly Today = new(2026, 12, 28);

    // The round 4 "good" test CV (made up: no real person or employer), line by line. A leading * marks a bold line.
    private static readonly string[] Good =
    [
        "*Alex Example", "Leeds · 07700 900123 · alex@example.com · linkedin.com/in/alex-example",
        "*Profile", "C# developer with four years building APIs for retail and finance clients.",
        "*Experience",
        "Software Engineer, Example Retail Ltd, Jan 2023 – Present",
        "• Cut checkout API response time by 40% by adding Redis caching in C# and ASP.NET Core.",
        "• Led the move of 12 services to Azure with CI/CD pipelines, saving £30,000 a year.",
        "• Built a REST API used by 300 staff, with SQL Server and Git.",
        "Junior Developer, Example Finance plc, Sep 2021 – Dec 2022",
        "• Rebuilt 14 SQL reports, cutting run time from 2 hours to 5 minutes.",
        "• Fixed 120 defects in a year.",
        "*Skills", "C#, ASP.NET Core, SQL Server, Azure, Git, CI/CD, REST",
        "*Education", "BSc Computer Science, University of Example, 2021",
    ];

    /// <summary>The same CV with each job title bold on its own line, above its employer and dates.</summary>
    private static readonly string[] BoldTitles = [.. Good.SelectMany(l => l switch
    {
        "Software Engineer, Example Retail Ltd, Jan 2023 – Present" => new[] { "*Software Engineer", "Example Retail Ltd, Jan 2023 – Present" },
        "Junior Developer, Example Finance plc, Sep 2021 – Dec 2022" => new[] { "*Junior Developer", "Example Finance plc, Sep 2021 – Dec 2022" },
        _ => new[] { l },
    })];

    private static readonly string[] CareerExperience = [.. Good.Select(l => l == "*Experience" ? "*Career Experience" : l)];

    private static readonly CvBenchmark DotNet = new("dotnet", null, 200, 200, 200,
    [
        new("C#", 88, 0.44), new("SQL Server", 40, 0.2), new("Azure", 30, 0.15), new("ASP.NET Core", 18, 0.09), new("Git", 12, 0.06),
    ], new DateOnly(2026, 12, 28));

    /// <summary>A one-page PDF as pdf.js reads it: one run of text per line, 16 points apart.</summary>
    private static CvFile Pdf(string[] lines) => new(CvFileKind.Pdf, 1, 595, 842,
        lines.Select((l, i) => new CvTextItem(l.TrimStart('*'), 50, 60 + i * 16, 400, 11, 1, Bold: l.StartsWith('*'))).ToList(), 0);

    private static CvGrade Grade(string[] lines)
    {
        var cv = CvText.Read(Pdf(lines));
        var market = CvMarket.Match(cv, DotNet, Today);
        var checks = CvConventions.Check(cv, Today).Concat(CvEvidence.Check(cv, Today)).Append(market!.Check).ToList();
        return CvGrading.Of(checks, market);
    }

    [Fact]
    public void A_bold_job_title_on_its_own_line_stays_inside_experience()
    {
        var cv = CvText.Read(Pdf(BoldTitles));

        var experience = cv.Section(CvSectionKind.Experience)!;
        Assert.Contains("Software Engineer", experience.Lines);
        Assert.Contains("Junior Developer", experience.Lines);
        Assert.Equal(new[] { 3, 2 }, CvEvidence.Jobs(cv, Today).Select(j => j.Bullets.Count));
        Assert.Equal(new[] { "", "Profile", "Experience", "Skills", "Education" }, cv.Sections.Select(s => s.Heading));
    }

    [Theory]
    [InlineData("Career Experience")]
    [InlineData("Professional Background")]
    [InlineData("Relevant Experience")]
    [InlineData("Employment History")]
    public void Other_names_for_experience_are_headings(string heading) =>
        Assert.Equal(CvSectionKind.Experience, CvText.HeadingKind(heading));

    [Fact]
    public void A_single_project_heading_ends_experience_so_the_project_isnt_read_as_a_job()
    {
        var cv = CvText.Read(CvFile.Pasted("""
            Experience
            Developer, Example Ltd, Jan 2022 – Present
            - Built a billing API used by 40 clients.
            Project
            Example Tracker, Mar 2024 – Jun 2024
            - Wrote a job tracker in Blazor.
            """));

        Assert.Single(CvEvidence.Jobs(cv, Today));
        Assert.Equal(CvSectionKind.Projects, cv.Sections.Last().Kind);
    }

    [Fact]
    public void A_bold_line_under_experience_with_nothing_job_like_below_is_still_a_heading()
    {
        string[] lines = [.. Good.Take(12), "*Volunteer Work", "Helped at a weekend coding club for children.", .. Good.Skip(12)];

        var cv = CvText.Read(Pdf(lines));

        Assert.Equal(CvSectionKind.Other, cv.Sections.Single(s => s.Heading == "Volunteer Work").Kind);
    }

    [Fact]
    public void The_good_cv_grades_the_same_with_bold_titles_or_a_career_experience_heading()
    {
        var plain = Grade(Good).Score;

        Assert.InRange(Grade(BoldTitles).Score, plain - 3, plain + 3);
        Assert.InRange(Grade(CareerExperience).Score, plain - 3, plain + 3);
    }

    [Fact]
    public void Experience_with_no_readable_jobs_says_so_instead_of_staying_quiet()
    {
        var cv = CvText.Read(CvFile.Pasted("""
            Work Experience
            Developer at Example Ltd
            Analyst at Example plc
            """));

        var verbs = CvEvidence.Check(cv, Today).Single(c => c.Code == "verbs");
        Assert.Equal(CvCheckStatus.Note, verbs.Status);
        Assert.StartsWith("We couldn't read your jobs under \"Work Experience\"", verbs.Found);
    }

    [Fact]
    public void A_cv_with_no_experience_heading_is_told_which_heading_to_use()
    {
        var cv = CvText.Read(CvFile.Pasted("Profile\nDeveloper with two years of experience."));

        Assert.StartsWith("We couldn't find an Experience section", CvEvidence.Check(cv, Today).Single(c => c.Code == "verbs").Found);
    }
}
