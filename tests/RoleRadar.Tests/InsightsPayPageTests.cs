using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;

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

    [Fact]
    public async Task Pay_over_time_says_how_many_weeks_are_recorded_until_there_are_eight()   // #118
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/insights?category=all"));

        Assert.Contains("Pay over time", page);
        Assert.Matches(@"(?s)Pay trends appear once 8 weeks have been recorded.*So far: annual salaries \d of 8 weeks, day rates \d of 8", page);
        Assert.DoesNotContain("<h3>Annual salary</h3>", page);
    }

    [Fact]
    public async Task With_eight_weeks_recorded_pay_over_time_is_shown_with_gaps_for_thin_weeks()   // #118
    {
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            db.MarketDays.AddRange(Enumerable.Range(1, 9).Select(i => new MarketDay
            {
                Day = today.AddDays(-7 * i), Category = MarketDay.AllCategories, RecordedAt = DateTimeOffset.UtcNow, LiveAdverts = 100,
                SalaryRoles = 40, SalaryP25 = 45_000, MedianSalary = 55_000 + i, SalaryP75 = 65_000,
                DayRateRoles = i == 3 ? 4 : 12, DayRateP25 = i == 3 ? null : 450, DayRateMedian = i == 3 ? null : 500, DayRateP75 = i == 3 ? null : 550,
            }));
            await db.SaveChangesAsync();
        }

        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/insights?category=all"));

        Assert.Contains("<h3>Annual salary</h3>", page);
        Assert.Contains("<h3>Day rate</h3>", page);
        Assert.Contains("Too few roles", page);
        Assert.DoesNotContain("Pay trends appear once", page);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
