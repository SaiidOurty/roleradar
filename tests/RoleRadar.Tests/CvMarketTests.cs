using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Round 3, CV4: the benchmark from live roles, and a CV matched against it.</summary>
public class CvMarketTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    private static RoleView Read(string skills, string title = "Senior .NET Developer")
    {
        var listing = Listing(title: title, location: $"Town {Guid.NewGuid():N}");
        listing.SkillNeeds = skills;
        return Role(listing);
    }

    private static List<RoleView> Market(int read, int unread = 0) =>
    [
        .. Enumerable.Range(0, read).Select(i => Read(i % 2 == 0 ? "+C#;+SQL Server;~Azure" : "+C#;+Docker")),
        .. Enumerable.Range(0, unread).Select(_ => Role(Listing(location: $"Town {Guid.NewGuid():N}"))),
    ];

    [Fact]
    public void The_benchmark_counts_only_roles_read_for_skills_and_ranks_essential_skills()
    {
        var b = CvMarket.Benchmark(Market(40, unread: 7), "dotnet", null, Today);

        Assert.Equal(47, b.LiveRoles);
        Assert.Equal(40, b.RolesRead);
        Assert.True(b.Enough);
        Assert.Equal(["C#", "Docker", "SQL Server"], b.Skills.Select(s => s.Skill).Order());
        Assert.Equal(("C#", 40, 1.0), (b.Skills[0].Skill, b.Skills[0].Roles, b.Skills[0].Share));
        Assert.DoesNotContain(b.Skills, s => s.Skill == "Azure");   // only nice to have
    }

    [Fact]
    public void Too_few_roles_read_gives_no_skills_and_no_match()
    {
        var b = CvMarket.Benchmark(Market(29, unread: 50), "dotnet", null, Today);

        Assert.False(b.Enough);
        Assert.Empty(b.Skills);
        Assert.Null(CvMarket.Match(CvText.Read(CvFixtures.OneColumn()), b, Today));
    }

    [Fact]
    public void A_level_narrows_the_roles()
    {
        var roles = Market(40).Concat(Enumerable.Range(0, 5).Select(_ => Read("+Python", "Junior Python Developer"))).ToList();

        Assert.Equal(5, CvMarket.Benchmark(roles, null, Seniority.Junior, Today).LiveRoles);
    }

    [Fact]
    public void Skills_in_the_latest_job_count_most_then_earlier_jobs_then_a_list()
    {
        var cv = CvText.Read(CvFile.Pasted("""
            Experience
            Engineer, A Ltd, Jan 2022 – Present
            - Built 6 C# services for the payments team.
            Developer, B Ltd, Mar 2019 - Dec 2021
            - Wrote 40 SQL Server reports for the finance team.
            Skills
            Docker, Kubernetes
            """));
        var match = CvMarket.Match(cv, CvMarket.Benchmark(Market(40), "dotnet", null, Today), Today)!;

        Assert.Equal(CvSkillUse.LatestJob, match.Skills.Single(s => s.Skill.Skill == "C#").Use);
        Assert.Equal(CvSkillUse.EarlierJob, match.Skills.Single(s => s.Skill.Skill == "SQL Server").Use);
        Assert.Equal(CvSkillUse.Listed, match.Skills.Single(s => s.Skill.Skill == "Docker").Use);
        // Weighted by share of roles: C# is in all 40, SQL Server and Docker in 20 each (round 4, PR 11).
        Assert.Equal((1 * 1 + 0.5 * 0.85 + 0.5 * 0.6) / 2, match.Share, 3);
        Assert.Equal(CvCheckStatus.Pass, match.Check.Status);
        Assert.Contains("3 of the 3", match.Check.Found);
        Assert.Contains("40 live roles", match.Check.Why);
    }

    [Fact]
    public void Missing_skills_are_only_named_as_if_youve_used_them()
    {
        var match = CvMarket.Match(CvText.Read(CvFile.Pasted("Skills\nPython")), CvMarket.Benchmark(Market(40), "dotnet", null, Today), Today)!;

        Assert.Equal(3, match.Missing.Count());
        Assert.Equal(CvCheckStatus.Fix, match.Check.Status);
    }

    // Round 4, PR 11: weigh skills by how often they're asked for.

    [Fact]
    public void Shares_count_only_roles_that_name_a_skill()
    {
        var roles = Market(40).Concat(Enumerable.Range(0, 10).Select(_ => Read(""))).ToList();   // read, named none

        var b = CvMarket.Benchmark(roles, "dotnet", null, Today);

        Assert.Equal((50, 40), (b.RolesRead, b.RolesNamingSkills));
        Assert.Equal(1.0, b.Skills.Single(s => s.Skill == "C#").Share);
    }

    [Fact]
    public void Too_few_roles_naming_a_skill_gives_no_benchmark()
    {
        var roles = Market(29).Concat(Enumerable.Range(0, 20).Select(_ => Read(""))).ToList();

        Assert.False(CvMarket.Benchmark(roles, "dotnet", null, Today).Enough);
    }

    [Fact]
    public void Another_stacks_language_is_left_out()
    {
        var roles = Market(40).Concat(Enumerable.Range(0, 20).Select(_ => Read("+C#;+C++;+Java;+Git;+TypeScript"))).ToList();

        var dotnet = CvMarket.Benchmark(roles, "dotnet", null, Today).Skills.Select(s => s.Skill).ToList();
        Assert.DoesNotContain("C++", dotnet);
        Assert.DoesNotContain("Java", dotnet);
        Assert.Contains("C#", dotnet);           // .NET's own language
        Assert.Contains("TypeScript", dotnet);   // listed as a .NET skill
        Assert.Contains("Git", dotnet);          // no stack's language
        Assert.Contains("Java", CvMarket.Benchmark(roles, "data", null, Today).Skills.Select(s => s.Skill));   // job families keep every language
        Assert.Contains(CvMarket.Benchmark(roles, null, null, Today).Skills, s => s.Skill == "C++");   // no category: every skill
    }

    [Fact]
    public void Missing_a_common_skill_costs_more_than_missing_a_rare_one()
    {
        var benchmark = new CvBenchmark("dotnet", null, 100, 100, 100,
            [new CvBenchmarkSkill("C#", 44, 0.44), new CvBenchmarkSkill("Docker", 6, 0.06)], Today);
        CvReading Cv(string skill) => CvText.Read(CvFile.Pasted($"Experience\nEngineer, A Ltd, Jan 2022 – Present\n- Built 6 {skill} services for the payments team."));

        var withCSharp = CvMarket.Match(Cv("C#"), benchmark, Today)!.Share;
        var withDocker = CvMarket.Match(Cv("Docker"), benchmark, Today)!.Share;

        Assert.Equal(0.44 / 0.5, withCSharp, 3);
        Assert.Equal(0.06 / 0.5, withDocker, 3);
    }

    [Fact]
    public void Security_clearance_saved_by_an_older_read_is_not_a_skill()
    {
        Assert.Equal(["C#"], SkillNeeds.Parse("+C#;+Security clearance").Select(a => a.Skill));
        Assert.DoesNotContain(CvMarket.Benchmark(Enumerable.Range(0, 40).Select(_ => Read("+C#;+Security clearance")), null, null, Today).Skills,
            s => s.Skill == "Security clearance");
    }

    private const string ChefCv = """
        Sam Example
        sam@example.com · 07700 900123 · Leeds
        Profile
        Head chef with ten years running busy kitchens, focused on seasonal menus and training young cooks.
        Work experience
        Head chef, Example Bistro, Leeds, Mar 2020 – Present
        - Wrote a seasonal menu of 40 dishes each quarter, lifting covers by 25%.
        - Trained 6 commis chefs, 4 of whom were promoted within a year.
        - Cut food waste by 30% by planning prep around bookings.
        Sous chef, Sample Hotel, York, Jan 2016 – Feb 2020
        - Ran the pass for 200 covers a night across two restaurants.
        - Managed stock orders worth £8,000 a week with 5 suppliers.
        Education
        Level 3 Diploma in Professional Cookery, Example College, 2012 – 2014
        Skills
        Menu planning, food safety, stock control, team leadership
        """;

    [Fact]
    public void A_cv_for_a_different_kind_of_job_is_capped_at_a_d()
    {
        var cv = CvText.Read(CvFile.Pasted(ChefCv));
        var match = CvMarket.Match(cv, CvMarket.Benchmark(Market(40), "dotnet", null, Today), Today)!;
        IReadOnlyList<CvCheck> checks = [.. CvConventions.Check(cv, Today), match.Check, .. CvEvidence.Check(cv, Today)];

        var grade = CvGrading.Of(checks, match, CvSense.Limit(cv, Today));

        Assert.Equal(0, grade.Parts.Single(p => p.Part == CvPart.MarketMatch).Score);
        Assert.Equal(CvGradeLimit.DifferentJob, grade.Limit);
        Assert.True(grade.Score <= CvMarket.DifferentJobCap);
        Assert.True(grade.Letter >= 'D');
        Assert.StartsWith("This CV is written for a different kind of job", CvSense.Explain(grade.Limit, cv.Words));
    }

    [Theory]
    [InlineData(0.19, true)]
    [InlineData(0.20, false)]
    public void The_cap_starts_under_a_market_score_of_20(double share, bool capped)
    {
        var market = new CvMarketMatch(new CvBenchmark("dotnet", null, 40, 40, 40, [new CvBenchmarkSkill("C#", 40, 1)], Today), [], share,
            new CvCheck("market", CvPart.MarketMatch, CvCheckStatus.Fix, "", "", "", CvSource.NationalCareersService));
        // Every other part passes, so the grade without a cap is a B: 65 points at 100 and 35 at 19 or 20.
        IReadOnlyList<CvCheck> checks = [.. new[] { CvPart.Readable, CvPart.Evidence, CvPart.UkConventions }
            .Select(p => new CvCheck("x", p, CvCheckStatus.Pass, "", "", "", CvSource.NationalCareersService))];

        var grade = CvGrading.Of(checks, market);

        Assert.Equal(capped, grade.Limit == CvGradeLimit.DifferentJob);
        Assert.Equal(capped ? (CvMarket.DifferentJobCap, 'D') : (72, 'B'), (grade.Score, grade.Letter));
    }
}

/// <summary>Round 3, CV4 in the real app: /api/cv-benchmark gives the benchmark only, and says when it's too thin.</summary>
public sealed class CvBenchmarkEndpointTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-cvbench-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task The_demo_market_is_too_thin_and_bad_input_is_refused()
    {
        var body = JsonDocument.Parse(await _app.Http.GetStringAsync("/api/cv-benchmark?category=dotnet&level=junior")).RootElement;

        Assert.Equal("dotnet", body.GetProperty("category").GetString());
        Assert.Equal("junior", body.GetProperty("level").GetString());
        Assert.False(body.GetProperty("enough").GetBoolean());
        Assert.True(body.GetProperty("rolesNamingSkills").GetInt32() <= body.GetProperty("rolesRead").GetInt32());   // round 4, PR 11
        Assert.Empty(body.GetProperty("skills").EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Http.GetAsync("/api/cv-benchmark?level=wizard")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Http.GetAsync("/api/cv-benchmark?level=2")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Http.GetAsync("/api/cv-benchmark?category=nope")).StatusCode);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
