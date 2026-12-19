using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Tests;

/// <summary>F5 PR 5 in the real app: the snapshot marks roles above market against its live roles, and pages show it.</summary>
public sealed class AboveMarketPageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-above-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task The_snapshot_marks_roles_by_the_rule_and_the_role_page_and_card_show_it()
    {
        var snapshot = await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync();
        var unmarked = snapshot.Roles.Select(r => r with { AboveMarket = null }).ToList();
        var expected = AboveMarket.Mark(unmarked, r => snapshot.IsLive(r.Cluster)).Where(r => r.AboveMarket is not null).Select(r => r.Cluster.Key);

        var marked = snapshot.Roles.Where(r => r.AboveMarket is not null).ToList();
        Assert.Equal(expected.Order(), marked.Select(r => r.Cluster.Key).Order());
        var role = Assert.IsType<RoleView>(marked.FirstOrDefault(r => snapshot.IsLive(r.Cluster)));   // the demo data has some

        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/roles/{role.Cluster.Key}"));
        Assert.Contains(role.AboveMarket!.Text, page);
        var list = WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/?category={role.Cluster.Category}"));
        Assert.Contains($"title=\"{role.AboveMarket.Text}\">Above market</span>", list);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
