using System.Net;
using Microsoft.Data.Sqlite;
using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Round 3, CV7: every rule listed with its source, and the CV grade kept with applications for the interview question.</summary>
public class CvCalibrationTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);

    [Fact]
    public void Every_check_is_listed_once_with_the_source_it_cites()
    {
        var cv = CvText.Read(CvFixtures.OneColumn());
        var market = CvMarket.Match(cv, new CvBenchmark("dotnet", null, 40, 40, 40, [new CvBenchmarkSkill("C#", 40, 1)], Today), Today)!;
        IReadOnlyList<CvCheck> checks = [.. CvConventions.Check(cv, Today), market.Check, .. CvEvidence.Check(cv, Today)];

        Assert.Equal(CvRules.All.Count, CvRules.All.Select(r => r.Code).Distinct().Count());
        Assert.Equal(checks.Select(c => c.Code).Order(), CvRules.All.Select(r => r.Code).Order());
        foreach (var check in checks)
        {
            var rule = CvRules.All.Single(r => r.Code == check.Code);
            Assert.Equal((check.Part, check.Title, check.Source), (rule.Part, rule.Title, rule.Source));
        }
    }

    [Theory]
    [InlineData('B', 0, 'B')]
    [InlineData('b', 30, 'B')]
    [InlineData('B', 31, null)]
    [InlineData('B', -1, null)]   // a check dated after the application
    [InlineData('F', 0, null)]
    public void A_recent_check_is_kept_with_the_application(char grade, int daysAgo, char? kept) =>
        Assert.Equal(kept, Applications.CvGradeFor(grade, Today.AddDays(-daysAgo), Today));

    [Fact]
    public void The_grade_and_interview_answer_travel_in_the_export()
    {
        var list = new[]
        {
            new AppliedRole("a", "Role a", ["reed:a"], null, Now, CvGrade: 'B', GotInterview: true),
            new AppliedRole("b", "Role b", ["reed:b"], null, Now, CvGrade: 'Z', GotInterview: true),   // edited by hand
        };

        var read = AppliedListFile.Parse(AppliedListFile.Serialize(list, Now)).Applications;

        Assert.Equal(('B', true), (read[0].CvGrade, read[0].GotInterview));
        Assert.Equal((null, null), ((char?)read[1].CvGrade, (bool?)read[1].GotInterview));
    }
}

/// <summary>Round 3, CV7 in the real app: /methodology#cv lists every rule.</summary>
public sealed class CvMethodologyPageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-cvmethod-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task The_methodology_page_lists_every_cv_rule_and_its_source()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/methodology"));

        Assert.Contains("<h2 id=\"cv\">How the CV check works</h2>", page);
        foreach (var rule in CvRules.All)
        {
            Assert.Contains(rule.Title + ".", page);
            Assert.Contains(rule.Source.Url, page);
        }
        Assert.Contains("Readable 20, Market match 35, Evidence 25, UK conventions 20", page);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
