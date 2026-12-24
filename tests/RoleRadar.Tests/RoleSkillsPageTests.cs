using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Tests;

/// <summary>#162 in the real app: the role page and the API show the skills a role's adverts call essential or nice to have.</summary>
public sealed class RoleSkillsPageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-skills-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task A_role_read_for_skills_shows_both_groups_and_one_not_read_shows_neither()
    {
        var snapshot = await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync();
        var read = snapshot.Roles.Single(r => r.Cluster.Title == "Junior .NET Developer").Cluster.Key;   // the demo data reads it
        var unread = snapshot.Roles.First(r => r.Cluster.Listings.All(l => l.SkillNeeds is null)).Cluster.Key;

        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/roles/{read}"));
        Assert.Contains("Essential skills", page);
        Assert.Contains("<span class=\"chip chip--essential\">Entity Framework</span>", page);
        Assert.Contains("Nice to have", page);
        Assert.DoesNotContain("Essential skills", WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/roles/{unread}")));

        var roles = JsonDocument.Parse(await _app.Http.GetStringAsync("/api/roles")).RootElement.EnumerateArray();
        var skills = roles.Single(r => r.GetProperty("id").GetString() == read).GetProperty("skills");
        Assert.Equal(["C#", "Entity Framework"], skills.GetProperty("essential").EnumerateArray().Select(e => e.GetString()!).Order());
        Assert.Equal(["Azure"], skills.GetProperty("niceToHave").EnumerateArray().Select(e => e.GetString()!));
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
