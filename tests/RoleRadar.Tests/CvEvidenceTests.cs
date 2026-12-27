using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Round 3, CV3: evidence checks on job bullets, and the fixed example library.</summary>
public class CvEvidenceTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    private static CvCheck Run(string code, string text) =>
        CvEvidence.Check(CvText.Read(CvFile.Pasted(text)), Today).Single(c => c.Code == code);

    private const string Strong = """
        Experience
        Senior Engineer, A Ltd, Jan 2022 – Present
        - Cut API response time by 40% with Redis caching.
        - Led the move of 12 services to .NET 8.
        - Mentored 3 junior developers to their first releases.
        Developer, B Ltd, Mar 2019 - Dec 2021
        - Built a reporting tool used by 200 staff.
        """;

    private const string Weak = """
        Experience
        Senior Engineer, A Ltd, Jan 2022 – Present
        - Responsible for maintaining the payments API.
        Developer, B Ltd, Mar 2019 - Dec 2021
        - Worked on the checkout page with the team.
        - Duties included writing unit tests for the service.
        - Helped with code reviews across the department.
        """;

    [Fact]
    public void Strong_bullets_pass_every_evidence_check()
    {
        foreach (var code in new[] { "verbs", "numbers", "duties", "recent" })
            Assert.Equal(CvCheckStatus.Pass, Run(code, Strong).Status);
    }

    [Fact]
    public void Weak_bullets_are_fixes_and_say_what_was_found()
    {
        var verbs = Run("verbs", Weak);
        Assert.Equal(CvCheckStatus.Fix, verbs.Status);
        Assert.Contains("0 of 4 bullets", verbs.Found);
        Assert.Equal(CvCheckStatus.Fix, Run("numbers", Weak).Status);
        var duties = Run("duties", Weak);
        Assert.Equal(CvCheckStatus.Fix, duties.Status);
        Assert.Contains("2 bullets read as a duty", duties.Found);
        Assert.Contains("Responsible for maintaining", duties.Found);
    }

    [Fact]
    public void The_latest_job_needs_the_most_detail() =>
        Assert.Equal(CvCheckStatus.Fix, Run("recent", Weak).Status);

    [Fact]
    public void No_bullets_means_notes_not_a_failing_grade()
    {
        var checks = CvEvidence.Check(CvText.Read(CvFile.Pasted("Skills\nC#, SQL")), Today);

        Assert.All(checks, c => Assert.Equal(CvCheckStatus.Note, c.Status));
    }

    [Theory]
    [InlineData("Led a team of four", true)]
    [InlineData("Migrated 12 services", true)]
    [InlineData("Worked on the API", false)]
    [InlineData("Assisted the lead", false)]
    [InlineData("Responsible for releases", false)]
    [InlineData("Red team exercises", false)]
    public void Action_starts(string bullet, bool expected) => Assert.Equal(expected, CvEvidence.StartsWithAction(bullet));

    [Fact]
    public void Every_evidence_fix_has_made_up_examples()
    {
        foreach (var code in new[] { "verbs", "numbers", "duties", "recent" })
            Assert.NotEmpty(CvRewrite.For(code));
        Assert.All(CvRewrite.Library, r => Assert.NotEqual(r.Before, r.After));
    }
}
