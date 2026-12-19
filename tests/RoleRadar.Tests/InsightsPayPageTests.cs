using System.Net;
using Microsoft.Data.Sqlite;

namespace RoleRadar.Tests;

/// <summary>F5 PR 4 on the real Insights page: the pay tables by category, level and region; no month chart.</summary>
public sealed class InsightsPayPageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-insights-pay-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task All_tech_shows_pay_by_category_with_day_rates_apart_and_by_region()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/insights?category=all"));

        Assert.Contains("Pay by category", page);
        Assert.Contains("Day rates by category", page);
        Assert.Contains("Pay by seniority", page);
        Assert.Contains("of salaried roles don't name a level", page);
        Assert.Contains("Pay by region", page);
        Assert.Matches(@"<th>Region</th><th class=""num"">Roles</th><th class=""num"">Lower quarter</th><th class=""num"">Median</th><th class=""num"">Upper quarter</th>", page);
        Assert.DoesNotContain("by month", page);
        Assert.DoesNotContain("Pay by location", page);
    }

    [Fact]
    public async Task One_category_has_no_category_pay_table() =>
        Assert.DoesNotContain("Pay by category", await _app.Http.GetStringAsync("/insights?category=dotnet"));

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
