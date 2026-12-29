using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Round 3, CV2: readability and UK-convention checks, each with what it found, why and a source.</summary>
public class CvConventionsTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    private static CvCheck Run(string code, CvReading cv) => CvConventions.Check(cv, Today).Single(c => c.Code == code);

    private static CvReading Paste(string text) => CvText.Read(CvFile.Pasted(text));

    [Fact]
    public void The_clean_one_column_cv_passes_the_readability_checks()
    {
        var checks = CvConventions.Check(CvText.Read(CvFixtures.OneColumn()), Today);

        // The spelling note is never graded, so it's a note even on a clean CV (round 4, PR 10); every other readable check passes.
        Assert.All(checks.Where(c => c.Part == CvPart.Readable && c.Code != "spelling"), c => Assert.Equal(CvCheckStatus.Pass, c.Status));
        Assert.Equal(CvCheckStatus.Note, checks.Single(c => c.Code == "spelling").Status);
        Assert.All(checks, c => Assert.StartsWith("https://", c.Source.Url));
        Assert.All(checks, c => Assert.False(string.IsNullOrWhiteSpace(c.Why)));
    }

    [Fact]
    public void Columns_and_a_scan_are_fixes()
    {
        Assert.Equal(CvCheckStatus.Fix, Run("columns", CvText.Read(CvFixtures.TwoColumn())).Status);
        Assert.Equal(CvCheckStatus.Fix, Run("text", CvText.Read(CvFixtures.ImageOnly())).Status);
    }

    [Fact]
    public void Personal_details_and_a_photo_are_found()
    {
        var cv = CvText.Read(CvFixtures.OneColumn() with { FirstPageImages = 1 });
        var withDetails = Paste("Date of birth: 1 May 1990\nNationality: Irish\nMarital status: married\nalex@example.com");

        Assert.Contains("a picture on the first page", Run("personal", cv).Found);
        var check = Run("personal", withDetails);
        Assert.Equal(CvCheckStatus.Fix, check.Status);
        Assert.Contains("a date of birth", check.Found);
        Assert.Contains("nationality", check.Found);
        Assert.Contains("marital status", check.Found);
    }

    [Fact]
    public void Single_page_apps_and_age_words_arent_personal_details() =>
        Assert.Equal(CvCheckStatus.Pass, Run("personal", Paste("Built a single page app for an age-verification service.\nalex@example.com")).Status);

    [Fact]
    public void Dates_in_two_formats_are_a_fix_and_one_format_passes()
    {
        var mixed = Paste("Experience\nEngineer, A Ltd, Jan 2022 – Present\nDeveloper, B Ltd, 03/2019 - 12/2021");
        var same = Paste("Experience\nEngineer, A Ltd, Jan 2022 – Present\nDeveloper, B Ltd, Mar 2019 - Dec 2021");

        Assert.Equal(CvCheckStatus.Fix, Run("dates", mixed).Status);
        Assert.Equal(CvCheckStatus.Pass, Run("dates", same).Status);
    }

    [Fact]
    public void Jobs_out_of_order_and_a_long_gap_are_found()
    {
        var cv = Paste("Experience\nDeveloper, B Ltd, Mar 2017 - Dec 2019\nEngineer, A Ltd, Jan 2022 – Present");

        Assert.Equal(CvCheckStatus.Fix, Run("order", cv).Status);
        var gaps = Run("gaps", cv);
        Assert.Equal(CvCheckStatus.Note, gaps.Status);
        Assert.Contains("Dec 2019 to Jan 2022", gaps.Found);
    }

    [Fact]
    public void Overlapping_jobs_leave_no_gap()
    {
        var cv = Paste("Experience\nLead, C Ltd, Jun 2021 – Present\nEngineer, A Ltd, Jan 2018 - Dec 2022\nDeveloper, B Ltd, Mar 2015 - Feb 2018");

        Assert.Equal(CvCheckStatus.Pass, Run("gaps", cv).Status);
        Assert.Equal(CvCheckStatus.Pass, Run("order", cv).Status);
    }

    [Fact]
    public void Linkedin_length_and_cliches()
    {
        Assert.Equal(CvCheckStatus.Pass, Run("linkedin", CvText.Read(CvFixtures.OneColumn())).Status);
        Assert.Equal(CvCheckStatus.Fix, Run("linkedin", Paste("alex@example.com")).Status);
        Assert.Equal(CvCheckStatus.Fix, Run("length", CvText.Read(new CvFile(CvFileKind.Pdf, 3, 595, 842, CvFixtures.OneColumn().Items))).Status);
        var cliche = Run("cliches", Paste("A hard-working team player with a proven track record."));
        Assert.Equal(CvCheckStatus.Fix, cliche.Status);
        Assert.Contains("\"team player\"", cliche.Found);
    }

    [Fact]
    public void Missing_standard_headings_are_named()
    {
        var check = Run("headings", Paste("Profile\nDeveloper.\nWork experience\nEngineer at A Ltd"));

        Assert.Equal(CvCheckStatus.Fix, check.Status);
        Assert.Contains("Education or Skills", check.Found);
    }
}
