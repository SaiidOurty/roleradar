using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 03: nonsense isn't graded, and skills a CV says it lacks or is learning earn nothing.</summary>
public class CvSenseTests
{
    private static readonly DateOnly Today = new(2026, 12, 28);

    private static readonly CvBenchmark DotNet = new("dotnet", null, 200, 200, 200,
    [
        new("C#", 88, 0.44), new("SQL Server", 40, 0.2), new("Azure", 30, 0.15), new("ASP.NET Core", 18, 0.09), new("Git", 12, 0.06),
        new("AI / LLMs", 12, 0.06), new("CI/CD", 10, 0.05),
    ], Today);

    // The round 4 test CVs (made up: no real person or employer), as their text reads.
    private const string Good = """
        Alex Example
        Leeds · 07700 900123 · alex@example.com · linkedin.com/in/alex-example
        Profile
        C# developer with four years building APIs for retail and finance clients.
        Experience
        Software Engineer, Example Retail Ltd, Jan 2023 – Present
        Cut checkout API response time by 40% by adding Redis caching in C# and ASP.NET Core.
        Led the move of 12 services to Azure with CI/CD pipelines, saving £30,000 a year.
        Built a REST API used by 300 staff, with SQL Server and Git.
        Junior Developer, Example Finance plc, Sep 2021 – Dec 2022
        Rebuilt 14 SQL reports, cutting run time from 2 hours to 5 minutes.
        Fixed 120 defects in a year.
        Skills
        C#, ASP.NET Core, SQL Server, Azure, Git, CI/CD, REST
        Education
        BSc Computer Science, University of Example, 2021
        """;

    private const string Gibberish = """
        Mr Fake
        fake@fake.com linkedin.com/in/fake
        Profile
        asdf qwer zxcv
        Experience
        Zorp Wizard, Fake Ltd, Jan 2023 – Present
        Xqzted 99% C# Azure SQL Server Web API REST ASP.NET Core CI/CD Git C++ SQL LLM banana.
        Blorped 88% C# Azure SQL Server REST ASP.NET Core CI/CD Git C++ SQL LLM fridge.
        Need 7 cheese.
        Zorp Trainee, Fake Ltd, Jan 2022 – Dec 2022
        Indeed 5 socks.
        Skills
        x
        Education
        none
        """;

    private static CvReading Read(string text) => CvText.Read(CvFile.Pasted(text));

    private static CvGrade Grade(CvReading cv)
    {
        var market = CvMarket.Match(cv, DotNet, Today)!;
        var checks = CvConventions.Check(cv, Today).Concat(CvEvidence.Check(cv, Today)).Append(market.Check).ToList();
        return CvGrading.Of(checks, market, CvSense.Limit(cv, Today));
    }

    private static CvSkillUse Use(CvReading cv, string skill) =>
        CvMarket.Match(cv, DotNet, Today)!.Skills.Single(s => s.Skill.Skill == skill).Use;

    [Fact]
    public void Nonsense_padded_with_skills_isnt_graded()
    {
        var cv = Read(Gibberish);

        Assert.Equal(CvGradeLimit.NotACv, CvSense.Limit(cv, Today));
        var grade = Grade(cv);
        Assert.False(grade.Graded);
        Assert.Empty(grade.TopFixes);
        Assert.StartsWith("We couldn't read this as a CV", CvSense.Explain(grade.Limit, cv.Words));
    }

    [Fact]
    public void The_good_cv_is_graded_without_a_limit()
    {
        var cv = Read(Good);

        Assert.Equal(CvGradeLimit.None, CvSense.Limit(cv, Today));
        var grade = Grade(cv);
        Assert.True(grade.Graded);
        Assert.Equal(CvGrading.Of(CvConventions.Check(cv, Today).Concat(CvEvidence.Check(cv, Today)).Append(CvMarket.Match(cv, DotNet, Today)!.Check).ToList(),
            CvMarket.Match(cv, DotNet, Today)).Score, grade.Score);
    }

    /// <summary>
    /// The live .NET benchmark on 29 Dec 2026 (/api/cv-benchmark?category=dotnet, 141 roles) without C++ and JavaScript,
    /// which round 4, PR 11 leaves out as other stacks' languages. The two skills that would take their places weren't in
    /// that answer, so they're left out rather than guessed.
    /// </summary>
    private static readonly CvBenchmark LiveDotNet = new("dotnet", null, 141, 141, 141,
    [
        new("C#", 62, 0.44), new("Azure", 20, 0.142), new("SQL Server", 17, 0.121), new("ASP.NET Core", 14, 0.099),
        new("Web API / REST", 14, 0.099), new("CI/CD", 13, 0.092), new("Git", 13, 0.092), new("SQL", 10, 0.071),
    ], new DateOnly(2026, 12, 29));

    [Fact]
    public void The_good_cv_stays_an_a_against_the_live_dotnet_market()
    {
        var cv = Read(Good);
        var match = CvMarket.Match(cv, LiveDotNet, Today)!;

        var grade = CvGrading.Of([.. CvConventions.Check(cv, Today), match.Check, .. CvEvidence.Check(cv, Today)], match, CvSense.Limit(cv, Today));

        Assert.Equal((CvGradeLimit.None, 'A'), (grade.Limit, grade.Letter));
    }

    [Fact]
    public void A_very_short_cv_is_capped()
    {
        var checks = new List<CvCheck> { new("a", CvPart.Readable, CvCheckStatus.Pass, "a", "a", "a", CvSource.Ladders) };

        var grade = CvGrading.Of(checks, null, CvGradeLimit.TooShort);

        Assert.Equal(CvSense.ShortCap, grade.Score);
        Assert.Equal('C', grade.Letter);
        Assert.True(Read("Experience\nDeveloper, Example Ltd, Jan 2020 – Present\n- Built a billing API used by 40 clients.").Words < CvSense.MinWords);
        Assert.Equal(CvGradeLimit.TooShort, CvSense.Limit(Read("Experience\nDeveloper, Example Ltd, Jan 2020 – Present\n- Built a billing API used by 40 clients.\n- Cut costs by 10% with the team."), Today));
    }

    [Fact]
    public void Skills_you_say_you_lack_or_are_learning_earn_nothing()
    {
        var cv = Read("""
            Profile
            Career changer. No experience yet with C#, Azure or SQL Server.
            Learning next:
            ASP.NET Core, Git
            Experience
            Barista, Example Coffee Ltd, Jan 2022 – Present
            - Served 300 customers a day and trained 4 new staff.
            """);

        var market = CvMarket.Match(cv, DotNet, Today)!;
        Assert.Equal(0, market.Share);
        Assert.All(new[] { "C#", "Azure", "SQL Server", "ASP.NET Core", "Git" }, s => Assert.Equal(CvSkillUse.Learning, Use(cv, s)));
        Assert.DoesNotContain(market.Missing, s => s.Skill == "C#");
    }

    [Theory]
    [InlineData("Keen to learn Azure in my next role.")]
    [InlineData("Currently learning Azure through Microsoft Learn.")]
    [InlineData("Refreshing my Azure knowledge.")]
    [InlineData("Not yet used Azure at work.")]
    public void A_hedged_sentence_doesnt_claim_the_skill(string sentence) =>
        Assert.Equal(CvSkillUse.Learning, Use(Read($"Profile\nDeveloper. {sentence}"), "Azure"));

    [Fact]
    public void Machine_learning_is_a_skill_not_a_hedge()
    {
        var cv = Read("Experience\nEngineer, Example Ltd, Jan 2022 – Present\n- Built machine learning models in C# for 3 clients.");

        Assert.Equal(CvSkillUse.LatestJob, Use(cv, "AI / LLMs"));
        Assert.Equal(CvSkillUse.LatestJob, Use(cv, "C#"));
    }

    [Fact]
    public void Azure_devops_is_ci_cd_not_azure()
    {
        var cv = Read("Experience\nEngineer, Example Ltd, Jan 2022 – Present\n- Set up release pipelines in Azure DevOps for 6 teams.");

        Assert.Equal(CvSkillUse.Missing, Use(cv, "Azure"));
        Assert.Equal(CvSkillUse.LatestJob, Use(cv, "CI/CD"));
    }

    [Fact]
    public void Using_an_ai_coding_assistant_isnt_ai_experience()
    {
        var cv = Read("Experience\nEngineer, Example Ltd, Jan 2022 – Present\n- Wrote C# services with Claude Code used as a pair programmer and GitHub Copilot.");

        Assert.Equal(CvSkillUse.Missing, Use(cv, "AI / LLMs"));
        Assert.Equal(CvSkillUse.LatestJob, Use(cv, "C#"));
    }

    [Fact]
    public void A_bullet_that_only_lists_skills_counts_as_listed_not_used()
    {
        Assert.True(CvClaims.IsKeywordList("C# Azure SQL Server REST ASP.NET Core CI/CD Git"));
        Assert.False(CvClaims.IsKeywordList("Built a REST API with C#, ASP.NET Core, SQL Server, Azure, Git and CI/CD."));

        var cv = Read("Experience\nEngineer, Example Ltd, Jan 2022 – Present\n- C# Azure SQL Server REST ASP.NET Core CI/CD Git\n- Cut build time by 30% for the team.");
        Assert.Equal(CvSkillUse.Listed, Use(cv, "C#"));
    }
}
