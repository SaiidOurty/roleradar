using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Tests;

/// <summary>
/// #146: a role page is static, with live islands only for the parts you interact with (the applied panel and the
/// Claude explainer). A role can list hundreds of adverts; an interactive page made the browser rebuild them all on load.
/// </summary>
public sealed partial class RolePageIslandsTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-islands-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task The_adverts_table_is_static_and_only_the_applied_panel_match_panel_and_explainer_are_interactive()
    {
        var snapshot = await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync();
        var role = snapshot.Roles.First(r => r.Cluster.Listings.Count > 1);

        var page = await _app.Http.GetStringAsync($"/roles/{role.Cluster.Key}");
        var islands = Islands(page);
        var outside = WebUtility.HtmlDecode(IslandBlock().Replace(page, ""));

        Assert.Equal(3, islands.Count);                                         // the applied panel, the match panel (F6) and the explainer
        Assert.Contains(islands, i => i.Contains("What is this job really?"));  // the explainer, prerendered
        Assert.Contains("Title as advertised", outside);                        // the adverts table stays outside them
        Assert.Contains("Why this score", outside);
        Assert.Contains($"<h1", outside);
        Assert.DoesNotContain("What is this job really?", outside);
        // The match needs the profile in the browser: prerendered empty and placed low, so its arrival moves nothing on screen.
        Assert.Single(islands, i => !i.Contains("applied-card") && !i.Contains("What is this job really?") && !i.Contains("<section"));
    }

    [Fact]
    public async Task The_applied_panel_is_prerendered_with_its_controls_disabled_so_nothing_moves_when_it_connects()
    {
        // #150: the panel used to appear only once the browser's list loaded, pushing the page down (CLS 0.127).
        var role = (await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync()).Roles.First();

        var panel = Islands(await _app.Http.GetStringAsync($"/roles/{role.Cluster.Key}")).Single(i => i.Contains("applied-card"));

        Assert.Contains("Applied for this role?", panel);
        Assert.Matches("<select[^>]*disabled", panel);
        Assert.Matches("<button[^>]*disabled[^>]*>Mark as applied</button>", panel);
    }

    [Fact]
    public async Task An_unknown_role_still_says_it_has_left_the_radar()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/roles/no-such-role"));

        Assert.Contains("This role has left the radar", page);
        Assert.Empty(Islands(page));
    }

    /// <summary>Each interactive server component's prerendered HTML, between its Blazor start and end markers.</summary>
    private static List<string> Islands(string page) => IslandBlock().Matches(page).Select(m => m.Value).ToList();

    [GeneratedRegex("""<!--Blazor:\{"type":"server".*?"prerenderId":"(?<id>[^"]+)".*?-->.*?<!--Blazor:\{"prerenderId":"\k<id>"\}-->""", RegexOptions.Singleline)]
    private static partial Regex IslandBlock();

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
