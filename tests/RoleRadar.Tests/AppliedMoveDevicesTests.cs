using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Tests;

/// <summary>
/// Fix prompt round 2, PR 10: the role page said "Saved only in this browser" and stopped there, so a list was lost on a
/// new device although the Applied page could already export and import it. The role page now points to Export, and the
/// Applied page's section has a fixed place to land on.
/// </summary>
public sealed class AppliedMoveDevicesTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-move-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task The_role_page_says_how_to_use_the_list_on_another_device()
    {
        var role = (await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync()).Roles.First();

        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/roles/{role.Cluster.Key}"));

        Assert.Contains("Using another device?", page);
        Assert.Contains("<a href=\"/applied#move\">Export your list</a>", page);
    }

    [Fact]
    public async Task The_applied_page_has_the_export_and_import_section_to_land_on()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/applied"));

        Assert.Contains("id=\"move\"", page);
        Assert.Contains("Use your list on another device", page);
        Assert.Contains("Import a list", page);
        Assert.Contains("doesn't store it", page);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
