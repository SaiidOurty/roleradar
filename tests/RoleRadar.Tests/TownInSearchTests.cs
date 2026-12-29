using System.Net;
using Microsoft.Data.Sqlite;
using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>Round 4, PR 18: a town typed at the end of the search is offered as a location, never switched to.</summary>
public class TownInSearchTests
{
    private static readonly Dictionary<string, GeoPoint> Points = new()
    {
        [PlaceLocator.Key("Peterborough")] = new(52.57, -0.24),
        [PlaceLocator.Key("Milton Keynes")] = new(52.04, -0.76),
        [PlaceLocator.Key("Reading")] = new(51.45, -0.97),
    };

    private static GeoPoint? PointOf(string place) => Points.TryGetValue(PlaceLocator.Key(place), out var p) ? p : null;

    [Theory]
    [InlineData("c# developer peterborough", "c# developer", "Peterborough")]
    [InlineData("Data Engineer Milton Keynes", "Data Engineer", "Milton Keynes")]   // two words before one
    [InlineData("java developer READING", "java developer", "Reading")]
    public void The_last_words_naming_a_known_place_are_offered_as_the_town(string search, string rest, string town) =>
        Assert.Equal(new TownSearch(rest, town), TownInSearch.Suggest(search, PointOf));

    [Theory]
    [InlineData("reading")]                      // nothing would be left to search for
    [InlineData("c# developer")]                 // no place
    [InlineData("python developer atlantis")]    // not a place Role Radar knows
    [InlineData("python developer scotland")]    // a whole nation, too broad to be near
    [InlineData(null)]
    public void Nothing_is_offered_without_a_known_town_and_something_to_search(string? search) =>
        Assert.Null(TownInSearch.Suggest(search, PointOf));
}

/// <summary>Round 4, PR 18 in the real app (its demo data has a Peterborough role).</summary>
public sealed class TownInSearchPageTests : IAsyncLifetime
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"roleradar-townsearch-{Guid.NewGuid():N}.db");
    private RealApp _app = null!;

    public async Task InitializeAsync() =>
        _app = await RealApp.StartAsync(new Dictionary<string, string> { ["ConnectionStrings:RoleRadar"] = $"Data Source={_file}" });

    [Fact]
    public async Task A_search_ending_in_a_town_offers_one_link_that_sets_both_boxes()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/?q=c%23%20developer%20peterborough"));

        Assert.Contains("Search <strong>c# developer</strong> near <strong>Peterborough</strong>?", page);
        Assert.Matches(@"href=""/\?[^""]*q=c%23%20developer[^""]*near=Peterborough""[^>]*data-town-search", page.Replace("&amp;", "&"));
    }

    [Fact]
    public async Task Following_the_link_searches_near_the_town()
    {
        var page = WebUtility.HtmlDecode(await _app.Http.GetStringAsync("/?q=c%23%20developer&near=Peterborough"));

        Assert.Matches(@"Using [^<]*Peterborough", page);
        Assert.DoesNotContain("data-town-search", page);
    }

    [Fact]
    public async Task A_search_that_already_finds_roles_or_has_a_place_offers_nothing()
    {
        Assert.DoesNotContain("data-town-search", await _app.Http.GetStringAsync("/?q=developer"));
        Assert.DoesNotContain("data-town-search", await _app.Http.GetStringAsync("/?q=developer%20peterborough&near=PE1"));
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _file, _file + "-wal", _file + "-shm" }) File.Delete(file);
    }
}
