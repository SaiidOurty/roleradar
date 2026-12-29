using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace RoleRadar.Tests;

/// <summary>F3.2 (#202) in the real app: /compare renders the comparison from its address, and role pages offer Compare.</summary>
public sealed class ComparePageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-compare-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    private async Task<string[]> RoleIds(int count)
    {
        using var roles = JsonDocument.Parse(await _app.Http.GetStringAsync("/api/roles"));
        return roles.RootElement.EnumerateArray().Take(count).Select(r => r.GetProperty("id").GetString()!).ToArray();
    }

    [Fact]
    public async Task Two_roles_and_a_gone_one_render_side_by_side_from_the_address()
    {
        var ids = await RoleIds(2);

        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/compare?roles={ids[0]},{ids[1]},reed-0"));

        Assert.Contains("<th scope=\"row\">Pay</th>", page);
        Assert.Contains("<th scope=\"row\">Signal score</th>", page);
        Assert.Contains($"href=\"/roles/{ids[0]}\"", page);
        Assert.Contains($"href=\"/roles/{ids[1]}\"", page);
        Assert.Contains("No longer listed", page);
        Assert.Contains($"href=\"/compare?roles={ids[1]},reed-0\"", page.Replace("%2C", ","));   // remove the first
        Assert.Contains("<meta name=\"robots\" content=\"noindex", page);
        Assert.Contains($"data-compare-page=\"{ids[0]},{ids[1]}\"", page);
    }

    [Fact]
    public async Task With_nothing_picked_the_page_says_how_to_start() =>
        Assert.Contains("Nothing to compare yet", await _app.Http.GetStringAsync("/compare"));

    [Fact]
    public async Task A_role_page_offers_compare_and_loads_the_script()
    {
        var id = (await RoleIds(1))[0];

        var page = await _app.Http.GetStringAsync($"/roles/{id}");

        Assert.Contains($"data-compare-add=\"{id}\"", page);
        Assert.Matches("<script defer src=\"/?js/compare[^\"]*\\.js\"", page);
    }

    // Round 4, PR 13: plain /compare must not wipe the picks; compare.js reads data-compare-asked to tell the two apart.

    [Fact]
    public async Task The_page_says_whether_its_address_named_any_roles()
    {
        Assert.Contains("data-compare-asked=\"false\"", await _app.Http.GetStringAsync("/compare"));
        Assert.Contains("data-compare-asked=\"true\"", await _app.Http.GetStringAsync("/compare?roles="));
        Assert.Contains("data-compare-asked=\"true\"", await _app.Http.GetStringAsync($"/compare?roles={(await RoleIds(1))[0]}"));
    }

    [Fact]
    public async Task Removing_the_last_role_links_to_an_empty_list_not_plain_compare()
    {
        var id = (await RoleIds(1))[0];

        var page = await _app.Http.GetStringAsync($"/compare?roles={id}");

        Assert.Contains("class=\"compare-remove\" href=\"/compare?roles=\"", page);
    }

    [Fact]
    public async Task Role_lists_and_role_pages_have_a_place_for_the_compare_count()
    {
        Assert.Contains("data-compare-count", await _app.Http.GetStringAsync("/"));
        Assert.Contains("data-compare-count", await _app.Http.GetStringAsync($"/roles/{(await RoleIds(1))[0]}"));
    }

    [Fact]
    public async Task The_privacy_policy_names_where_the_picks_are_kept() =>
        Assert.Contains("roleradar.compare", await _app.Http.GetStringAsync("/privacy"));

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
