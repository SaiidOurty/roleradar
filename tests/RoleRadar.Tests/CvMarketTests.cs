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
        .. Enumerable.Range(0, read).Select(i => Read(i % 2 == 0 ? "+C#;+SQL;~Azure" : "+C#;+Docker")),
        .. Enumerable.Range(0, unread).Select(_ => Role(Listing(location: $"Town {Guid.NewGuid():N}"))),
    ];

    [Fact]
    public void The_benchmark_counts_only_roles_read_for_skills_and_ranks_essential_skills()
    {
        var b = CvMarket.Benchmark(Market(40, unread: 7), "dotnet", null, Today);

        Assert.Equal(47, b.LiveRoles);
        Assert.Equal(40, b.RolesRead);
        Assert.True(b.Enough);
        Assert.Equal(["C#", "Docker", "SQL"], b.Skills.Select(s => s.Skill).Order());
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
            - Wrote 40 SQL reports for the finance team.
            Skills
            Docker, Kubernetes
            """));
        var match = CvMarket.Match(cv, CvMarket.Benchmark(Market(40), "dotnet", null, Today), Today)!;

        Assert.Equal(CvSkillUse.LatestJob, match.Skills.Single(s => s.Skill.Skill == "C#").Use);
        Assert.Equal(CvSkillUse.EarlierJob, match.Skills.Single(s => s.Skill.Skill == "SQL").Use);
        Assert.Equal(CvSkillUse.Listed, match.Skills.Single(s => s.Skill.Skill == "Docker").Use);
        Assert.Equal((1 + 0.85 + 0.6) / 3, match.Share, 3);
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
