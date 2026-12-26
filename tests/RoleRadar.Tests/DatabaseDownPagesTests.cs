using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Tests;

/// <summary>
/// The pages that read the database for one optional part still load while it's down: the rest comes from the analysed
/// snapshot held in memory (issue #29). Runs the whole app (<see cref="RealApp"/>), as deployed, on the demo data.
/// </summary>
public sealed class DatabaseDownPagesTests : IDisposable
{
    private const string Unavailable = "temporarily unavailable";
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-dbdown-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Role_insights_and_status_pages_still_load_without_the_database()
    {
        await using var app = await RealApp.StartAsync(new Dictionary<string, string>
        {
            ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}",
        });
        var snapshot = await app.Services.GetRequiredService<MarketSnapshotService>().RefreshAsync();
        var role = snapshot.Roles[0].Cluster;
        var rolePage = $"/roles/{Uri.EscapeDataString(role.Key)}";
        var pages = new Dictionary<string, string>
        {
            [rolePage] = WebUtility.HtmlEncode(role.Title),
            ["/insights"] = "Market insights",
            ["/status"] = "Status",
        };
        foreach (var (path, _) in pages)
            Assert.DoesNotContain(Unavailable, await (await app.Http.GetAsync(path)).Content.ReadAsStringAsync());

        // The database goes away: its file is deleted, so every read now fails ("no such table").
        SqliteConnection.ClearAllPools();
        File.Delete(_file);

        var answers = new Dictionary<string, (HttpStatusCode Status, string Body)>();
        foreach (var path in pages.Keys)
        {
            var response = await app.Http.GetAsync(path);
            answers[path] = (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        Assert.Equal(pages.Keys.Select(p => $"{p} 200"), answers.Select(a => $"{a.Key} {(int)a.Value.Status}"));
        foreach (var (path, shows) in pages)
        {
            var body = answers[path].Body;
            Assert.Contains(shows, body);         // the page itself, from the snapshot
            // With a note where the database part would be. A role page has none while Claude's explainer is off (fix
            // prompt round 2, PR 8): it reads nothing from the database, so it has nothing to say is unavailable.
            if (path == rolePage) Assert.DoesNotContain(Unavailable, body);
            else Assert.Contains(Unavailable, body);
            foreach (var secret in new[] { _file, "Data Source", "Exception", "no such table", "   at " })
                Assert.DoesNotContain(secret, body);
        }
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
