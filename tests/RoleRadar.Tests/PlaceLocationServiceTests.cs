using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Places;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// Storing place locations: each name is searched once, unlocated ones weekly, everything again when the rules or files
/// change, and stored coordinates survive outages and worse answers. Searches are answered from the recorded
/// postcodes.io responses in Fixtures/postcodes-io-places.json.
/// </summary>
public sealed class PlaceLocationServiceTests : IDisposable
{
    private readonly TestDb _store = new();
    private readonly LogRecorder _logs = new();
    private RoleRadarDbContext _db => _store.Context;

    private static readonly JsonElement Recorded =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "postcodes-io-places.json"))).RootElement.GetProperty("responses");

    // A small slice of the real files, so tests can make a second version of them.
    private static PlaceReferenceData Reference(string hash = "v1", params string[] corrections) => new(
        ["code,name,latitude,longitude,area_km2", "E07000207,Elmbridge,51.3610,-0.3944,95.5", "E06000065,North Yorkshire,54.0937,-1.5503,8051.1"],
        ["name,latitude,longitude,reason,evidence", "Royston,,,Can't tell which Royston,Advert says only Royston", .. corrections],
        hash);

    /// <summary>Answers place searches from the recordings; a name not recorded has no matches.</summary>
    private sealed class FakePlaces(Func<string, HttpResponseMessage>? respond = null) : HttpMessageHandler
    {
        public List<string> Searched { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var q = Uri.UnescapeDataString(request.RequestUri!.Query.Split("q=")[1]);
            Searched.Add(q);
            return Task.FromResult(respond?.Invoke(q) ?? Answer(q));
        }

        public static HttpResponseMessage Answer(string q) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(Recorded.TryGetProperty(q, out var r) ? r.GetRawText() : """{"status":200,"result":null}"""),
        };
    }

    private PlaceLocationService Service(FakePlaces places, PlaceReferenceData? reference = null, DateTimeOffset? now = null) =>
        new(_db, new PlaceSearchClient(new HttpClient(places), _logs.For<PlaceSearchClient>()) { PauseBetweenCalls = TimeSpan.Zero },
            reference ?? Reference(), new FixedClock(now ?? Now), _logs.For<PlaceLocationService>());

    private async Task AdvertisedIn(params string[] places)
    {
        _db.Listings.AddRange(places.Select(p => Listing(location: p)));
        await _db.SaveChangesAsync();
    }

    private async Task<PlaceLocationRecord> Stored(string name) =>
        await _store.NewContext().PlaceLocations.SingleAsync(p => p.Key == PlaceLocator.Key(name));

    [Fact]
    public async Task Each_place_name_is_located_once_and_searched_only_when_a_search_can_help()
    {
        await AdvertisedIn("Cambridge", "Cambridge, Cambridgeshire", "Elmbridge", "Royston", "Gloucestershire", "Switzerland");
        var places = new FakePlaces();

        Assert.Equal(2, await Service(places).RunAsync());   // Cambridge and Elmbridge got coordinates

        // Not searched: Royston (reviewed) and Gloucestershire (a county). Elmbridge is a district, searched for its own town.
        Assert.Equal(["Cambridge", "Elmbridge", "Switzerland"], places.Searched.Order());
        Assert.Equal(PlaceOutcome.Town, (await Stored("Cambridge")).Outcome);
        Assert.Equal(PlaceOutcome.District, (await Stored("Elmbridge")).Outcome);
        Assert.Equal((PlaceOutcome.ReviewedNoPlace, null), ((await Stored("Royston")).Outcome, (await Stored("Royston")).Latitude));
        Assert.Equal(PlaceOutcome.TooBroad, (await Stored("Gloucestershire")).Outcome);
        Assert.Equal(PlaceOutcome.NotFound, (await Stored("Switzerland")).Outcome);

        places.Searched.Clear();
        Assert.Equal(0, await Service(places).RunAsync());
        Assert.Empty(places.Searched);
    }

    [Fact]
    public async Task Unlocated_names_are_retried_after_a_week_and_located_ones_are_not()
    {
        await AdvertisedIn("Cambridge", "Switzerland");
        await Service(new FakePlaces()).RunAsync();

        var places = new FakePlaces();
        await Service(places, now: Now.AddDays(6)).RunAsync();
        Assert.Empty(places.Searched);

        await Service(places, now: Now + PlaceLocationService.RetryUnlocatedAfter).RunAsync();
        Assert.Equal(["Switzerland"], places.Searched);
    }

    [Fact]
    public async Task Every_name_is_checked_again_when_the_rules_or_files_change()
    {
        await AdvertisedIn("Cambridge", "Elmbridge");
        await Service(new FakePlaces()).RunAsync();

        var places = new FakePlaces();
        Assert.Equal(0, await Service(places, Reference("v2")).RunAsync());   // same answers: nothing moved

        Assert.Equal(["Cambridge", "Elmbridge"], places.Searched.Order());
        Assert.Equal(Reference("v2").Version, (await Stored("Cambridge")).Version);
    }

    [Fact]
    public async Task During_an_outage_stored_coordinates_stay_and_searching_stops_after_three_failures()
    {
        await AdvertisedIn("Cambridge", "Oxford", "Luton", "Leeds", "Sunderland");
        await Service(new FakePlaces()).RunAsync();
        var located = await _store.NewContext().PlaceLocations.AsNoTracking().ToListAsync();

        var down = new FakePlaces(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        Assert.Equal(0, await Service(down, Reference("v2")).RunAsync());

        Assert.Equal(3, down.Searched.Count);
        var after = await _store.NewContext().PlaceLocations.AsNoTracking().ToListAsync();
        Assert.Equal(located.Select(p => (p.Key, p.Latitude, p.Longitude, p.Outcome)), after.Select(p => (p.Key, p.Latitude, p.Longitude, p.Outcome)));
        Assert.All(after, p => Assert.Equal(Reference().Version, p.Version));   // still due: checked again next poll

        var up = new FakePlaces();
        await Service(up, Reference("v2")).RunAsync();
        Assert.Equal(5, up.Searched.Count);
    }

    [Fact]
    public async Task A_new_name_whose_search_fails_is_not_stored_so_the_next_poll_tries_it()
    {
        await AdvertisedIn("Cambridge");

        await Service(new FakePlaces(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests))).RunAsync();

        Assert.Empty(await _store.NewContext().PlaceLocations.ToListAsync());
    }

    [Fact]
    public async Task Coordinates_are_never_replaced_by_an_ambiguous_or_weaker_answer()
    {
        await AdvertisedIn("Farnham");
        await Service(new FakePlaces()).RunAsync();
        var town = await Stored("Farnham");

        // The place data changes so that only villages called Farnham are found: that would need review, not replace the town.
        var villagesOnly = new FakePlaces(q => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"status":200,"result":[{"name_1":"Farnham","local_type":"Village","county_unitary":"Dorset","latitude":50.93,"longitude":-2.08}]}"""),
        });
        Assert.Equal(0, await Service(villagesOnly, Reference("v2")).RunAsync());

        var kept = await Stored("Farnham");
        Assert.Equal((PlaceOutcome.Town, town.Latitude, town.Longitude), (kept.Outcome, kept.Latitude, kept.Longitude));
        Assert.Equal(Reference("v2").Version, kept.Version);   // the check happened; the answer was not taken
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Farnham") && e.Message.Contains("NeedsReview"));
    }

    [Fact]
    public async Task A_name_whose_key_would_not_fit_its_column_is_skipped_and_the_rest_are_still_located()
    {
        // "&" becomes " and " in the key, so a name that fits the adverts' 200-character location can make a longer key.
        var oversized = "Ash" + string.Concat(Enumerable.Repeat(" & Ash", 30));
        Assert.True(oversized.Length <= 200 && PlaceLocator.Key(oversized).Length > PlaceLocationRecord.MaxKeyLength);
        await AdvertisedIn(oversized, "Cambridge");

        await Service(new FakePlaces()).RunAsync();

        var stored = await _store.NewContext().PlaceLocations.AsNoTracking().ToListAsync();
        Assert.Equal(["cambridge"], stored.Select(p => p.Key));
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("too long"));
    }

    [Fact]
    public async Task Each_poll_logs_how_many_place_names_are_located_and_why_the_rest_are_not()
    {
        await AdvertisedIn("Cambridge", "Elmbridge", "Gloucestershire", "North Yorkshire");

        await Service(new FakePlaces()).RunAsync();

        var summary = Assert.Single(_logs.Starting("Places:"));
        Assert.Equal((2, 4), ((int)summary["Located"]!, (int)summary["Names"]!));
        Assert.Contains("TooBroad 1 (Gloucestershire)", (string)summary["Unlocated"]!);
        Assert.Contains("DistrictTooLarge 1 (North Yorkshire)", (string)summary["Unlocated"]!);
    }

    [Fact]
    public async Task A_town_sharing_its_name_is_listed_for_review_until_a_person_confirms_it()
    {
        await AdvertisedIn("Farnham", "Chester-le-Street");

        await Service(new FakePlaces()).RunAsync();
        await Service(new FakePlaces()).RunAsync();                  // nothing due
        await Service(new FakePlaces(), Reference("v1b")).RunAsync();   // every name re-checked: still flagged, not warned again

        Assert.Equal(4, (await Stored("Farnham")).SharesNameWith);
        Assert.Equal(0, (await Stored("Chester Le Street")).SharesNameWith);   // the only place of the name
        var flagged = Assert.Single(_logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Farnham"));
        Assert.Contains("4 other places", flagged.Message);
        Assert.Contains("Village in Dorset", flagged.Message);
        Assert.All(_logs.Starting("Places:"), summary => Assert.Equal((1, "Farnham"), ((int)summary["ToReview"]!, (string)summary["Review"]!)));

        // Reviewed: a confirming correction row, with its reason and evidence, takes it off the list.
        var reviewed = Reference("v2", "Farnham,51.2148,-0.7990,\"Farnham, Surrey\",Advert says Farnham Surrey");
        await Service(new FakePlaces(), reviewed).RunAsync();

        Assert.Equal((PlaceOutcome.Corrected, 0), ((await Stored("Farnham")).Outcome, (await Stored("Farnham")).SharesNameWith));
        Assert.Equal(0, (int)_logs.Starting("Places:")[^1]["ToReview"]!);
    }

    public void Dispose() => _store.Dispose();
}
