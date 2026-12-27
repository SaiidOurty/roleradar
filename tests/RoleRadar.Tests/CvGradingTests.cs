using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Round 3, CV5: grades from the checks, the top fixes, and the downloadable report.</summary>
public class CvGradingTests
{
    private static readonly CvSource Src = CvSource.NationalCareersService;

    private static CvCheck C(string code, CvPart part, CvCheckStatus status) => new(code, part, status, code, $"found {code}", "why", Src);

    [Fact]
    public void Parts_are_graded_on_passes_and_notes_dont_count()
    {
        var grade = CvGrading.Of(
        [
            C("a", CvPart.Readable, CvCheckStatus.Pass), C("b", CvPart.Readable, CvCheckStatus.Fix), C("n", CvPart.Readable, CvCheckStatus.Note),
            C("e", CvPart.Evidence, CvCheckStatus.Pass),
            C("u", CvPart.UkConventions, CvCheckStatus.Note),
        ], market: null);

        Assert.Equal(50, grade.Parts.Single(p => p.Part == CvPart.Readable).Score);
        Assert.Equal(100, grade.Parts.Single(p => p.Part == CvPart.Evidence).Score);
        Assert.Null(grade.Parts.Single(p => p.Part == CvPart.UkConventions).Score);
        Assert.Null(grade.Parts.Single(p => p.Part == CvPart.MarketMatch).Score);   // no target: not graded
        Assert.Equal((int)Math.Round((20 * 50 + 25 * 100) / 45.0), grade.Score);   // 78
        Assert.Equal('B', grade.Letter);
    }

    [Theory]
    [InlineData(85, 'A')]
    [InlineData(84, 'B')]
    [InlineData(70, 'B')]
    [InlineData(55, 'C')]
    [InlineData(40, 'D')]
    [InlineData(39, 'E')]
    [InlineData(0, 'E')]
    public void Letters(int score, char letter) => Assert.Equal(letter, CvGrading.LetterFor(score));

    [Fact]
    public void Top_fixes_are_the_ones_worth_most()
    {
        var grade = CvGrading.Of(
        [
            C("r1", CvPart.Readable, CvCheckStatus.Fix), C("r2", CvPart.Readable, CvCheckStatus.Pass), C("r3", CvPart.Readable, CvCheckStatus.Pass), C("r4", CvPart.Readable, CvCheckStatus.Pass),
            C("e1", CvPart.Evidence, CvCheckStatus.Fix), C("e2", CvPart.Evidence, CvCheckStatus.Pass),
            C("u1", CvPart.UkConventions, CvCheckStatus.Fix),
            C("m", CvPart.MarketMatch, CvCheckStatus.Fix),
        ], market: null);

        Assert.Equal(["m", "u1", "e1"], grade.TopFixes.Select(f => f.Code));   // 35, 20, 12.5; r1 is worth 5
    }

    [Fact]
    public void A_real_cv_gets_a_grade_and_a_report_without_its_text()
    {
        var today = new DateOnly(2026, 12, 26);
        var cv = CvText.Read(CvFixtures.OneColumn());
        IReadOnlyList<CvCheck> checks = [.. CvConventions.Check(cv, today), .. CvEvidence.Check(cv, today)];
        var grade = CvGrading.Of(checks, null);

        var md = CvReport.Markdown(grade, checks, null, ".NET / C#, senior", today, "https://roleradar.uk");

        Assert.StartsWith($"# CV check: {grade.Letter} ({grade.Score} out of 100)", md);
        Assert.Contains("aiming for .NET / C#, senior", md);
        Assert.Contains("| Market match | 35 | not graded |", md);
        Assert.Contains("[National Careers Service: CV sections](https://nationalcareers.service.gov.uk/careers-advice/cv-sections)", md);
        Assert.DoesNotContain("alex.example@example.com", md);
        Assert.DoesNotContain("Redis caching", md);
    }
}
