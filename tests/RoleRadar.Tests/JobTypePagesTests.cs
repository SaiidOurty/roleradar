using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 07a: a page per job type, offered to search engines only with 10+ roles, settled over 14 days.</summary>
public sealed class JobTypePagesTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-jobtypes-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    private static IEnumerable<int> Days(params (int Roles, int Days)[] runs) => runs.SelectMany(r => Enumerable.Repeat(r.Roles, r.Days));

    [Fact]
    public void The_first_day_sets_the_start_and_nothing_at_all_is_not_indexed()
    {
        Assert.True(JobPages.IsIndexed(Days((12, 1))));
        Assert.False(JobPages.IsIndexed(Days((3, 1))));
        Assert.False(JobPages.IsIndexed([]));
    }

    [Fact]
    public void An_indexed_page_drops_out_only_after_14_days_in_a_row_below_10()
    {
        Assert.True(JobPages.IsIndexed(Days((12, 30), (9, 13))));
        Assert.False(JobPages.IsIndexed(Days((12, 30), (9, 14))));
        // A day back at 10 starts the count again.
        Assert.True(JobPages.IsIndexed(Days((12, 30), (9, 13), (10, 1), (9, 13))));
    }

    [Fact]
    public void A_small_page_comes_in_only_after_14_days_in_a_row_at_10_or_more()
    {
        Assert.False(JobPages.IsIndexed(Days((3, 20), (10, 13))));
        Assert.True(JobPages.IsIndexed(Days((3, 20), (10, 14))));
    }

    [Fact]
    public void Each_category_is_judged_on_its_own_rows_and_the_whole_market_row_is_ignored()
    {
        var start = new DateOnly(2026, 12, 1);
        var days = Enumerable.Range(0, 20).SelectMany(i => new[]
        {
            new MarketDay { Day = start.AddDays(i), Category = "dotnet", LiveRoles = 40 },
            new MarketDay { Day = start.AddDays(i), Category = "rust", LiveRoles = 3 },
            new MarketDay { Day = start.AddDays(i), Category = MarketDay.AllCategories, LiveRoles = 900 },
        });
        Assert.Equal(["dotnet"], JobPages.IndexedTypes(days));
    }

    [Fact]
    public void The_description_states_the_facts_and_leaves_out_an_unknown_median()
    {
        var dotnet = Categories.Find("dotnet")!;
        var withPay = JobPages.TypeDescription(dotnet, 141, 230, new PaySummary(60, 50_000, 62_500, 75_000), 0.31);
        Assert.Contains($"141 live UK {dotnet.Name} roles from 230 adverts", withPay);
        Assert.Contains("£62,500 (60 roles)", withPay);
        Assert.InRange(withPay.Length, PageDescription.Shortest, PageDescription.Longest);

        var withoutPay = JobPages.TypeDescription(dotnet, 12, 14, new PaySummary(4, null, null, null), 0.5);
        Assert.DoesNotContain("Median", withoutPay);
        Assert.Contains("50% hide pay", withoutPay);
    }

    [Fact]
    public async Task Every_type_page_has_its_own_title_and_canonical_and_the_sitemap_lists_only_indexed_ones()
    {
        var indexed = await Indexed();
        Assert.NotEmpty(indexed);
        var sitemap = await _app.Http.GetStringAsync("/sitemap.xml");
        foreach (var category in Categories.All)
        {
            var path = JobPages.TypePath(category.Key);
            var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync(path));
            Assert.Contains($"<title>{JobPages.TypeTitle(category)}</title>", page);
            Assert.Contains($"<h1", page);
            if (indexed.Contains(category.Key))
            {
                Assert.Matches($"<link rel=\"canonical\" href=\"[^\"]*{Regex.Escape(path)}\"", page);
                Assert.DoesNotContain("noindex", page);
                Assert.Contains($"{path}</loc>", sitemap);
            }
            else
            {
                Assert.Contains("<meta name=\"robots\" content=\"noindex\"", page);
                Assert.DoesNotContain($"{path}</loc>", sitemap);
            }
        }
    }

    [Fact]
    public async Task The_roles_page_for_an_indexed_type_points_its_canonical_at_the_type_page()
    {
        var key = (await Indexed()).Order().First();
        var page = await _app.Http.GetStringAsync($"/?category={key}");
        Assert.Matches($"<link rel=\"canonical\" href=\"[^\"]*{Regex.Escape(JobPages.TypePath(key))}\"", page);
        Assert.Matches("<link rel=\"canonical\" href=\"[^\"]*/\"", await _app.Http.GetStringAsync("/?category=all"));
    }

    [Fact]
    public async Task An_unknown_type_says_so_and_is_not_indexed()
    {
        var page = await _app.Http.GetStringAsync("/jobs/cobol-wizardry");
        Assert.Contains("We don't have that job type", WebUtility.HtmlDecode(page));
        Assert.Contains("noindex", page);
    }

    private async Task<IReadOnlySet<string>> Indexed()
    {
        using var scope = _app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<JobTypeIndex>().IndexedAsync();
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
