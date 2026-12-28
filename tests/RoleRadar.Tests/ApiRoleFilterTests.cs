using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>
/// Round 4, PR 05: /api/roles and /feed.xml read every filter a roles-page link can carry. hideClearance and
/// hideUkNationalsOnly had no property on <see cref="RoleFilter"/>, so they were dropped without a word.
/// </summary>
public sealed class ApiRoleFilterTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-filters-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public void Every_parameter_a_roles_link_can_carry_is_bound_by_the_api_filter()
    {
        var bound = typeof(RoleFilter).GetProperties()
            .Select(p => p.GetCustomAttribute<FromQueryAttribute>()?.Name).OfType<string>().ToHashSet(StringComparer.Ordinal);

        Assert.All(RoleQueryLink.Names.Append(RoleQueryLink.OldClearance), name => Assert.Contains(name, bound));
    }

    [Theory]
    [InlineData("1", false)]
    [InlineData("true", false)]
    [InlineData("0", true)]
    public void Hide_clearance_reaches_the_query(string value, bool include) =>
        Assert.Equal(include, new RoleFilter { HideClearance = value }.Parse().Query!.IncludeClearance);

    [Fact]
    public void The_old_clearance_name_and_hide_uk_nationals_only_reach_the_query()
    {
        Assert.False(new RoleFilter { OldClearance = "false" }.Parse().Query!.IncludeClearance);
        Assert.False(new RoleFilter { HideUkNationalsOnly = "1" }.Parse().Query!.IncludeUkNationalsOnly);
    }

    [Fact]
    public async Task The_api_returns_the_same_roles_as_the_page_with_clearance_and_nationals_only_hidden()
    {
        var snapshot = await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync();
        async Task<int> Count(string query) => JsonDocument.Parse(await _app.Http.GetStringAsync($"/api/roles?{query}")).RootElement.GetArrayLength();

        Assert.Equal(snapshot.LiveRoles.Count(r => !HardRequirements.NeedsClearance(r.Cluster)), await Count("hideClearance=1"));
        Assert.Equal(snapshot.LiveRoles.Count(r => !HardRequirements.UkNationalsOnly(r.Cluster)), await Count("hideUkNationalsOnly=1"));
        Assert.Equal(await Count("hideClearance=1"), await Count("clearance=false"));
    }

    [Theory]
    [InlineData("/api/roles?hideClearance=yes")]
    [InlineData("/api/roles?hideUkNationalsOnly=maybe")]
    [InlineData("/feed.xml?hideClearance=yes")]
    public async Task A_bad_value_is_refused_rather_than_ignored(string url) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Http.GetAsync(url)).StatusCode);

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
