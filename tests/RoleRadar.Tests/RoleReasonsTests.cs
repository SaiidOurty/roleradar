using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#168 (Feature 7, part a): the role list shows the one or two reasons that moved each role's score most.</summary>
public sealed class RoleReasonsTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-reasons-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    private static RoleView Analysed(params JobListing[] listings) => Assert.Single(MarketAnalyzer.Analyze(listings, Now).Roles);

    [Fact]
    public void A_fresh_direct_role_says_so()
    {
        var listing = Listing(company: "Contoso Health", poster: PosterType.DirectEmployer, firstSeenDaysAgo: 3);

        Assert.Equal("Direct employer · New this week", RoleReasons.Line(Analysed(listing), Now));
    }

    [Fact]
    public void The_biggest_changes_come_first_and_labels_worth_no_points_are_left_out()
    {
        // Reposted twice (-30) outweighs agency only and hidden pay (-10 each); the tie keeps the scorer's order.
        var role = Analysed(Listing(min: null, max: null, firstSeenDaysAgo: 30), Listing(min: null, max: null, firstSeenDaysAgo: 20),
            Listing(min: null, max: null, firstSeenDaysAgo: 10));

        Assert.Equal("Re-posted 2 times · Agency only", RoleReasons.Line(role, Now));
        Assert.Equal(-SignalScorer.AgencyOnlyPenalty, role.Signal.Flags.Single(f => f.Code == "agency-only").Points);
        Assert.DoesNotContain(RoleReasons.Top(role.Signal), f => f.Points == 0);
    }

    [Fact]
    public void Every_flag_the_scorer_can_raise_has_a_short_form()
    {
        var known = new[] { "direct-employer", "agency-only", "multi-agency", "many-places", "multi-location", "reposted", "long-running",
            "fresh", "hidden-salary", "copied-advert", "contract-no-rate", "visa-sponsor", "company-verified", "company-new", "company-failing", "company-is-agency", "scam.upfront-fee" };
        var role = Analysed(Listing()).Cluster;

        foreach (var code in known)
            Assert.NotEqual(code, RoleReasons.Short(new SignalFlag(code, FlagSeverity.Info, "", 0), role, Now));
    }

    [Fact]
    public async Task The_role_list_shows_each_roles_reasons()
    {
        var snapshot = await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync();
        var role = snapshot.LiveRoles.First(r => RoleReasons.Top(r.Signal).Count == 2);

        var list = WebUtility.HtmlDecode(await _app.Http.GetStringAsync($"/?category={role.Cluster.Category}"));

        Assert.Contains($"Why {role.Signal.Score}: </span>{RoleReasons.Line(role, snapshot.GeneratedAt)}</p>", list);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
