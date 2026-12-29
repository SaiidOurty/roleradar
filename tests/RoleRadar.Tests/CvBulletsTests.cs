using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 10: whole bullets read, real numbers counted, action verbs from a list. Made-up CVs only.</summary>
public class CvBulletsTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    private static CvTextItem At(string text, double x, double y, double width = 0, bool bold = false) => new(text, x, y, width, 11, 1, bold);

    private static CvFile Pdf(params CvTextItem[] body) => new(CvFileKind.Pdf, 1, 595, 842,
    [
        At("Sam Example", 50, 40, 100, bold: true), At("sam@example.com", 50, 56, 110),
        At("Work experience", 50, 90, 120, bold: true), At("Developer, Example Ltd, Jan 2022 – Present", 50, 108, 300),
        .. body,
        At("Education", 50, 400, 70, bold: true), At("BSc Computing, Example University, 2018 – 2021", 50, 418, 300),
        At("Skills", 50, 450, 40, bold: true), At("C#, SQL, Azure", 50, 468, 100),
    ]);

    private static IReadOnlyList<string> Bullets(CvFile file) => CvEvidence.Jobs(CvText.Read(file), Today).SelectMany(j => j.Bullets).ToList();

    [Fact]
    public void A_two_line_bullet_ending_saving_6_hours_a_week_is_one_bullet_with_a_number()
    {
        var cv = CvText.Read(CvFile.Pasted("""
            Sam Example
            sam@example.com
            Work experience
            Developer, Example Ltd, Jan 2022 – Present
            - Automated the weekly sales report in Python for the finance team,
              saving 6 hours a week
            Education
            BSc Computing, Example University, 2018 – 2021
            Skills
            C#, SQL
            """));

        var bullet = Assert.Single(CvEvidence.Jobs(cv, Today).SelectMany(j => j.Bullets));
        Assert.EndsWith("saving 6 hours a week", bullet);
        Assert.Equal("1 of 1 bullet have a number (%, £, time, users, volume).", CvEvidence.Check(cv, Today).Single(c => c.Code == "numbers").Found);
    }

    [Fact]
    public void Numbers_on_a_bullets_second_line_are_found()
    {
        // A mark drawn on its own, the text after it, and each bullet's second line starting where its text starts.
        var bullets = Bullets(Pdf(
            At("•", 52, 130, 4), At("Moved the customer portal and its reporting jobs to Azure App Service,", 62, 130, 480), At("Cutting hosting costs by 20% in the first quarter", 62, 144, 280),
            At("•", 52, 162, 4), At("Rewrote the nightly import so it no longer failed on large files,", 62, 162, 470), At("Down from 3 failures a week to none", 62, 176, 220),
            At("•", 52, 194, 4), At("Added contract tests between the payments service and the shop,", 62, 194, 460), At("Catching 14 breaking changes before release", 62, 208, 250),
            At("•", 52, 226, 4), At("Took over the support rota for the booking platform from the vendor,", 62, 226, 480), At("Answering 200 tickets a month", 62, 240, 180)));

        Assert.Equal(4, bullets.Count);
        Assert.All(bullets, b => Assert.True(CvEvidence.HasNumber(b), b));
    }

    [Fact]
    public void Without_marks_a_line_that_ran_to_the_margin_continues_on_the_next()
    {
        var bullets = Bullets(Pdf(
            At("Moved the customer portal and its nightly reporting jobs onto Azure App Service and", 50, 130, 500),
            At("Azure Functions, cutting hosting costs by a fifth", 50, 144, 280),
            At("Wrote the onboarding guide that new starters now use in their first week", 50, 162, 420)));

        Assert.Equal(2, bullets.Count);
        Assert.StartsWith("Moved the customer portal", bullets[0]);
        Assert.EndsWith("by a fifth", bullets[0]);
    }

    [Theory]
    [InlineData("Moved 12 services to Azure", true)]
    [InlineData("Cut hosting costs by 20%", true)]
    [InlineData("Led 5 engineers through the migration", true)]
    [InlineData("Taught Python to 30 students", true)]
    [InlineData("Saved £40k a year on licences", true)]
    [InlineData("Upgraded the API to .NET 8", false)]
    [InlineData("Wrote services in C# 12", false)]
    [InlineData("Moved the app to Python 3.11", false)]
    [InlineData("Rolled out Windows 11 to the office", false)]
    [InlineData("Stored uploads in S3 and ran jobs on EC2", false)]
    [InlineData("Shipped the mobile app in 2021", false)]
    [InlineData("Built a booking site (2019)", false)]
    public void Only_real_numbers_count(string bullet, bool counts) => Assert.Equal(counts, CvEvidence.HasNumber(bullet));

    [Theory]
    [InlineData("Manage the release calendar for four teams", true)]
    [InlineData("Maintained the build pipeline", true)]
    [InlineData("Improving test coverage across the API", true)]
    [InlineData("Dealt with escalations from key clients", true)]
    [InlineData("Optimised slow SQL queries", true)]
    [InlineData("Led the move to containers", true)]
    [InlineData("Need to be able to work alone", false)]
    [InlineData("Indeed, the team grew", false)]
    [InlineData("Worked on the payments service", false)]
    [InlineData("Helping the team with releases", false)]
    public void Action_verbs_come_from_a_list(string bullet, bool action) => Assert.Equal(action, CvEvidence.StartsWithAction(bullet));
}
