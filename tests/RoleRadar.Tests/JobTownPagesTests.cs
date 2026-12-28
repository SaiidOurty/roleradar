using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Places;
using RoleRadar.Web;

namespace RoleRadar.Tests;

/// <summary>
/// Round 4, PR 07b: a page per town, built from the ONS districts with London as one, counting the roles placed in the town,
/// and offered to search engines only after 14 recorded days at 10 or more roles.
/// </summary>
public sealed class JobTownPagesTests : IAsyncLifetime
{
    private static readonly JobTownMap Map = new(PlaceReferenceData.Load().Districts);
    private static readonly GeoPoint Peterborough = new(52.5695, -0.2405);
    private static readonly GeoPoint Camden = new(51.5390, -0.1426);
    private static readonly GeoPoint Croydon = new(51.3727, -0.0982);

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-towns-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync()
    {
        var settings = new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" };
        await using (var first = await RealApp.StartAsync(settings))   // creates the database with the demo adverts
        {
            await using var scope = first.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            var version = scope.ServiceProvider.GetRequiredService<PlaceReferenceData>().Version;
            foreach (var (name, lat, lon) in new[] { ("Peterborough", 52.5695, -0.2405), ("London", 51.5155, -0.0922), ("Manchester", 53.4808, -2.2426) })
            {
                db.PlaceLocations.RemoveRange(db.PlaceLocations.Where(p => p.Key == PlaceLocator.Key(name)));
                db.PlaceLocations.Add(new PlaceLocationRecord { Key = PlaceLocator.Key(name), Name = name, Latitude = lat, Longitude = lon, Outcome = PlaceOutcome.Town, Version = version, CheckedAt = DateTimeOffset.UtcNow });
            }
            await db.SaveChangesAsync();
        }
        _app = await RealApp.StartAsync(settings);
    }

    [Theory]
    [InlineData("Bristol, City of", "Bristol", "bristol")]
    [InlineData("City of Edinburgh", "Edinburgh", "edinburgh")]
    [InlineData("Glasgow City", "Glasgow", "glasgow")]
    [InlineData("Herefordshire, County of", "Herefordshire", "herefordshire")]
    [InlineData("Milton Keynes", "Milton Keynes", "milton-keynes")]
    [InlineData("Brighton and Hove", "Brighton and Hove", "brighton-and-hove")]
    public void District_names_become_town_names_and_slugs(string district, string name, string slug)
    {
        Assert.Equal(name, JobTownMap.TownName(district));
        Assert.Equal(slug, JobTownMap.Slug(name));
    }

    [Fact]
    public void The_London_boroughs_are_one_London_and_every_other_district_its_own_town()
    {
        Assert.NotNull(Map.Find("london"));
        Assert.Null(Map.Find("westminster"));
        Assert.Null(Map.Find("camden"));
        Assert.Equal("london", Map.TownAt(Camden)!.Slug);
        Assert.Equal("london", Map.TownAt(Croydon)!.Slug);
        Assert.Equal("peterborough", Map.TownAt(Peterborough)!.Slug);
        Assert.Equal(Map.Towns.Count, Map.Towns.Select(t => t.Slug).Distinct().Count());
        Assert.Equal(PlaceReferenceData.Load().Districts.Count - 32, Map.Towns.Count);   // 33 London districts become 1
    }

    [Fact]
    public void Roles_count_in_the_towns_they_are_placed_in_and_remote_ones_in_none()
    {
        // A role's places are read as towns first ("Camden" is London), then located.
        var points = new Dictionary<string, GeoPoint> { ["Peterborough"] = Peterborough, ["London"] = Camden };
        var here = TestData.Role(TestData.Listing(location: "Peterborough"));
        var london = TestData.Role(TestData.Listing(location: "Camden, London"));
        var both = TestData.Role(TestData.Listing(location: "Peterborough"), TestData.Listing(company: "Other Recruitment", location: "London"));
        var remote = TestData.Role(TestData.Listing(title: "Remote .NET Developer", location: "Peterborough", description: "This role is fully remote."));
        var unplaced = TestData.Role(TestData.Listing(location: "Nowhere Special"));

        var byTown = Map.RolesByTown([here, london, both, remote, unplaced], p => points.TryGetValue(p, out var g) ? g : null);

        Assert.Equal([here, both], byTown["peterborough"]);
        Assert.Equal([london, both], byTown["london"]);
        Assert.Equal(2, byTown.Count);
    }

    [Fact]
    public void A_town_comes_in_only_after_14_recorded_days_at_10_or_more_and_a_missing_day_counts_as_none()
    {
        var start = new DateOnly(2026, 12, 1);
        IEnumerable<TownDay> Days(string town, int roles, int from, int count) =>
            Enumerable.Range(from, count).Select(i => new TownDay { Day = start.AddDays(i), Town = town, LiveRoles = roles });

        Assert.Empty(JobPages.IndexedTowns(Days("leeds", 19, 0, 13)));
        Assert.Equal(["leeds"], JobPages.IndexedTowns(Days("leeds", 19, 0, 14)));
        // York drops to none (no rows) while Leeds keeps every day recorded: York leaves after 14 such days, not before.
        var rows = Days("leeds", 19, 0, 50).Concat(Days("york", 12, 0, 20)).ToList();
        Assert.Contains("york", JobPages.IndexedTowns(rows.Where(d => d.Day < start.AddDays(33))));
        Assert.DoesNotContain("york", JobPages.IndexedTowns(rows.Where(d => d.Day < start.AddDays(34))));
    }

    [Fact]
    public void A_town_description_states_its_facts()
    {
        var text = JobPages.TownDescription(Map.Find("peterborough")!, 23, 29, new PaySummary(19, 40_000, 51_000, 60_000), 0.13);
        Assert.Contains("23 live tech roles in Peterborough from 29 adverts", text);
        Assert.InRange(text.Length, PageDescription.Shortest, PageDescription.Longest);

        var none = JobPages.TownDescription(Map.Find("london")!, 0, 0, new PaySummary(0, null, null, null), 0);
        Assert.StartsWith("0 live tech roles in London right now.", none);
        Assert.DoesNotContain("%", none);   // a share of no roles is unknown, so it isn't stated
    }

    [Fact]
    public async Task Recording_stores_todays_roles_per_town_and_a_new_town_page_works_but_is_not_indexed_yet()
    {
        await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync();   // recording uses the analysis in memory
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TownHistoryService>().RecordAsync();
            await scope.ServiceProvider.GetRequiredService<TownHistoryService>().RecordAsync();   // again the same day: replaced, not doubled
            var rows = await scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>().TownDays.ToListAsync();
            Assert.Contains(rows, r => r.Town == "peterborough" && r.LiveRoles > 0);
            Assert.Equal(rows.Count, rows.Select(r => (r.Day, r.Town)).Distinct().Count());
        }

        var path = JobPages.TownPath("peterborough");
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync(path));
        Assert.Contains("<title>Tech jobs in Peterborough · Role Radar</title>", page);
        Assert.Contains("<h1", page);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\"", page);   // one recorded day, not 14
        Assert.Contains("live roles", page);
        Assert.DoesNotContain($"{path}</loc>", await _app.Http.GetStringAsync("/sitemap.xml"));
    }

    [Fact]
    public void A_type_in_a_town_has_its_own_address_and_comes_in_only_after_14_days_like_a_town()
    {
        Assert.Equal("/jobs/dotnet/in/milton-keynes", JobPages.TypeTownPath("dotnet", "milton-keynes"));
        var start = new DateOnly(2026, 12, 1);
        IEnumerable<TypeTownDay> Days(string category, int roles, int count) =>
            Enumerable.Range(0, count).Select(i => new TypeTownDay { Day = start.AddDays(i), Category = category, Town = "leeds", LiveRoles = roles });

        Assert.Empty(JobPages.IndexedTypeTowns(Days("data", 11, 13)));
        Assert.Equal(["data/leeds"], JobPages.IndexedTypeTowns(Days("data", 11, 14).Concat(Days("java", 4, 14))));
    }

    [Fact]
    public void A_types_towns_count_only_its_own_roles_most_first()
    {
        var points = new Dictionary<string, GeoPoint> { ["Peterborough"] = Peterborough, ["London"] = Camden };
        var dotnetHere = TestData.Role(TestData.Listing(title: ".NET Developer", location: "Peterborough"));
        var dotnetLondon = new[] { "Acme", "Bolt", "Crest" }
            .Select(c => TestData.Role(TestData.Listing(title: ".NET Developer", company: c + " Recruitment", location: "London"))).ToList();
        // The analysis sets a role's type; a test cluster is .NET unless told otherwise.
        var dataHere = TestData.Role(new RoleCluster { Key = "data-1", Category = "data", Listings = [TestData.Listing(title: "Data Engineer", location: "Peterborough")] });
        var byTown = Map.RolesByTown([dotnetHere, dataHere, .. dotnetLondon], p => points.TryGetValue(p, out var g) ? g : null);
        var dotnet = Categories.Find(dotnetHere.Cluster.Category)!;

        var towns = JobPages.TownsFor(dotnet, Map, byTown);

        Assert.Equal([("london", 3), ("peterborough", 1)], towns.Select(x => (x.Town.Slug, x.Roles)));
    }

    [Fact]
    public async Task Recording_also_stores_each_type_per_town_and_the_type_in_town_page_works_but_is_not_indexed_yet()
    {
        await _app.Services.GetRequiredService<MarketSnapshotService>().GetAsync();
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TownHistoryService>().RecordAsync();
            var db = scope.ServiceProvider.GetRequiredService<RoleRadarDbContext>();
            var towns = await db.TownDays.ToListAsync();
            var types = await db.TypeTownDays.ToListAsync();
            Assert.Contains(types, r => r.Category == "dotnet" && r.Town == "peterborough" && r.LiveRoles > 0);
            // Every role has one type, so the type counts in a town add up to the town's own.
            Assert.All(towns, t => Assert.Equal(t.LiveRoles, types.Where(r => r.Town == t.Town && r.Day == t.Day).Sum(r => r.LiveRoles)));
        }

        var path = JobPages.TypeTownPath("dotnet", "peterborough");
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync(path));
        Assert.Contains($"<title>{JobPages.TypeTownTitle(Categories.Find("dotnet")!, Map.Find("peterborough")!)}</title>", page);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\"", page);
        Assert.DoesNotContain($"{path}</loc>", await _app.Http.GetStringAsync("/sitemap.xml"));
        Assert.Contains("We don't have that page", WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/jobs/cobol/in/peterborough")));
        Assert.Contains("We don't have that page", WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/jobs/dotnet/in/atlantis")));
    }

    [Fact]
    public async Task An_unknown_town_says_so_and_is_not_indexed()
    {
        var page = await _app.Http.GetStringAsync("/jobs/in/atlantis");
        Assert.Contains("We don't have a page for that town", WebUtility.HtmlDecode(page));
        Assert.Contains("noindex", page);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
