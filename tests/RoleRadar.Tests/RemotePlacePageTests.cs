using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Tests;

/// <summary>#164 in the real app: a remote role says "Remote (UK)" on its page and on the list, and only once.</summary>
public sealed class RemotePlacePageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-remote-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task A_remote_role_shows_remote_uk_on_its_page_and_in_the_list()
    {
        var snapshot = await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync();
        var remote = snapshot.Roles.First(r => r.Cluster.Title == "C# Developer" && RoleQuery.IsRemote(r));

        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/roles/{remote.Cluster.Key}"));
        Assert.Contains("Remote (UK)</span>", page);
        Assert.DoesNotContain(">Remote</span>", page);   // the working-pattern chip doesn't repeat it

        var list = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/?category=dotnet&mode=remote"));
        Assert.Contains("Remote (UK)", list);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
