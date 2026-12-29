using RoleRadar.Core;
using RoleRadar.Infrastructure.Demo;
using RoleRadar.Infrastructure.Places;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Web;

using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#140: the insights figures are worked out once per snapshot and category, not on every request.</summary>
public class InsightsReportsTests
{
    private static readonly UkRegions Regions = UkRegionsData.Load();

    [Fact]
    public void The_same_snapshot_and_category_reuse_one_report()
    {
        var reports = new InsightsReports(Regions);
        var snapshot = MarketAnalyzer.Analyze(DemoData.Generate(Now), Now);

        Assert.Same(reports.Get(snapshot, null), reports.Get(snapshot, null));
        Assert.Same(reports.Get(snapshot, "data"), reports.Get(snapshot, "data"));
        Assert.NotSame(reports.Get(snapshot, null), reports.Get(snapshot, "data"));
    }

    [Fact]
    public void A_new_snapshot_gets_a_new_report()
    {
        var reports = new InsightsReports(Regions);

        Assert.NotSame(reports.Get(MarketAnalyzer.Analyze(DemoData.Generate(Now), Now), null),
                       reports.Get(MarketAnalyzer.Analyze(DemoData.Generate(Now), Now), null));
    }

    [Fact]
    public void The_report_holds_the_same_figures_the_page_used_to_work_out()
    {
        var snapshot = MarketAnalyzer.Analyze(DemoData.Generate(Now), Now);
        var live = snapshot.LiveRolesIn(null).ToList();

        var report = new InsightsReports(Regions).Get(snapshot, null);

        Assert.Equal(live.Count, report.Live.Count);
        Assert.Equal(Insights.Skills(live, Categories.AllSkills).Take(25).Select(s => s.Skill), report.Skills.Select(s => s.Skill));
        var pay = Insights.PayStated(live, snapshot.KindOf);   // by the snapshot's advertiser kinds (round 4, PR 12)
        Assert.Equal((pay.Adverts, pay.Stated, pay.Share), (report.PayStated.Adverts, report.PayStated.Stated, report.PayStated.Share));
        Assert.Equal(pay.Groups, report.PayStated.Groups);
        Assert.NotNull(report.ByCategory);                       // only for all of tech
        Assert.Null(new InsightsReports(Regions).Get(snapshot, "data").ByCategory);
    }
}

/// <summary>#140 in the real app: insights served from the cache, and the advert table kept lean.</summary>
public sealed class ServedPerformanceTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-perf-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task Insights_pages_are_built_from_one_report_per_snapshot_and_category()
    {
        var snapshot = await _app.Services.GetRequiredService<RoleRadar.Infrastructure.Ingestion.MarketSnapshotService>().GetAsync();
        var reports = _app.Services.GetRequiredService<InsightsReports>();

        Assert.Equal(System.Net.HttpStatusCode.OK, (await _app.Http.GetAsync("/insights")).StatusCode);
        var first = reports.Get(snapshot, null);
        Assert.Equal(System.Net.HttpStatusCode.OK, (await _app.Http.GetAsync("/insights")).StatusCode);
        Assert.Same(first, reports.Get(snapshot, null));
    }

    [Fact]
    public async Task The_pay_rows_by_kind_of_advertiser_read_as_separate_sentences()
    {
        var page = await _app.Http.GetStringAsync("/insights");

        // #315: Razor drops the line break between the rows, which ran them together as "20%.Agencies".
        Assert.Contains("</span> <span>Agencies: ", page);
        Assert.DoesNotContain("</span><span>Agencies", page);
    }

    [Fact]
    public async Task The_advert_table_has_no_inline_icon_per_row()
    {
        var snapshot = await _app.Services.GetRequiredService<RoleRadar.Infrastructure.Ingestion.MarketSnapshotService>().GetAsync();
        var role = snapshot.Roles.OrderByDescending(r => r.Cluster.Listings.Count).First();

        var page = await _app.Http.GetStringAsync($"/roles/{Uri.EscapeDataString(role.Cluster.Key)}");
        var start = page.IndexOf("for this role</h2>", StringComparison.Ordinal);
        var table = page[start..page.IndexOf("</table>", start, StringComparison.Ordinal)];

        Assert.True(role.Cluster.Listings.Count > 1);
        Assert.DoesNotContain("<svg", table);     // demo adverts carry no links, so link rows are checked on the live site
        Assert.Equal(role.Cluster.Listings.Count(l => !string.IsNullOrEmpty(l.Url)), table.Split("class=\"ext-link\"").Length - 1);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
