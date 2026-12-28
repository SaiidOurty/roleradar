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

    [Fact]
    public async Task The_skills_filter_hides_roles_needing_a_skill_you_dont_have_in_the_api_and_the_list()
    {
        async Task<string[]> Ids(string query) =>
            JsonDocument.Parse(await _app.Http.GetStringAsync($"/api/roles?{query}")).RootElement.EnumerateArray()
                .Select(r => r.GetProperty("id").GetString()!).ToArray();
        var everyone = await Ids("");

        Assert.DoesNotContain("demo-1008", await Ids("skills=C%23"));   // it also needs Entity Framework
        Assert.Contains("demo-1008", await Ids("skills=c%23%7Centity%20framework"));
        // Round 4, PR 04: roles whose essential skills aren't known are left out unless unknownSkills=true.
        Assert.Equal(everyone.Length - 1, (await Ids("skills=C%23&unknownSkills=true")).Length);
        Assert.True((await Ids("skills=C%23")).Length < everyone.Length - 1);
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Http.GetAsync("/api/roles?unknownSkills=true")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Http.GetAsync("/api/roles?skills=Juggling")).StatusCode);

        var list = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/?category=dotnet&skills=C%23"));
        Assert.Contains("Skills I have (1)", list);
        Assert.Contains("Entity Framework", list);   // offered: the category's roles call it essential
        Assert.DoesNotContain("/roles/demo-1008", list);
        Assert.Contains("whose skills we don't know", list);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
