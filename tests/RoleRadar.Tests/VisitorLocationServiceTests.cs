using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Places;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// Turning a visitor's town, city or postcode into a location (#38), with the real shipped files (districts,
/// corrections, postcode districts) and postcodes.io answered from the recordings in Fixtures/postcodes-io-places.json.
/// </summary>
public sealed class VisitorLocationServiceTests : IDisposable
{
    private static readonly JsonElement Recorded =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "postcodes-io-places.json"))).RootElement.GetProperty("responses");
    private static readonly PlaceReferenceData Reference = PlaceReferenceData.Load();
    private static readonly PostcodeDistricts Districts = PostcodeDistricts.Load();

    // postcodes.io /outcodes/BT1, recorded 2026-12-14 (trimmed).
    private const string Bt1 = """{"status":200,"result":{"outcode":"BT1","longitude":-5.9285096693989,"latitude":54.599779833333315,"admin_district":["Belfast"],"country":["Northern Ireland"]}}""";

    private readonly TestDb _store = new();
    private readonly LogRecorder _logs = new();
    private readonly FakePostcodesIo _http = new();
    private readonly MutableClock _clock = new(Now);
    private readonly VisitorLookupCache _cache;
    private readonly RoleRadarOptions _options = new();
    private VisitorCallBudget? _budget;

    public VisitorLocationServiceTests() => _cache = new(_clock);

    private RoleRadarDbContext Db => _store.Context;
    private VisitorCallBudget Budget => _budget ??= new(_clock, Options.Create(_options));

    private VisitorLocationService Service(string visitor = "visitor-a") => new(Districts, Reference,
        new PlaceSearchClient(new HttpClient(_http), _logs.For<PlaceSearchClient>()) { PauseBetweenCalls = TimeSpan.Zero },
        new PostcodeDistrictClient(new HttpClient(_http), _logs.For<PostcodeDistrictClient>()),
        _cache, Budget, Scopes(), _logs.For<VisitorLocationService>(), new VisitorKey(visitor));

    /// <summary>Gives the service this test's database, as the app's scopes would.</summary>
    private IServiceScopeFactory Scopes() =>
        new ServiceCollection().AddScoped(_ => _store.NewContext()).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    /// <summary>
    /// A recorded name that only a search can answer: no correction row and not a council district. Farnham was this
    /// until #60 confirmed it with a correction (#65).
    /// </summary>
    private const string Searched = "Chester Le Street";

    [Fact]
    public void The_name_these_tests_search_for_has_no_local_answer()
    {
        Assert.True(Reference.CorrectionFor(Searched) is null, $"{Searched} now has a correction row: pick another recorded name that needs a search.");
        Assert.Null(Reference.DistrictFor(Searched));
    }

    private Task<VisitorLookup> Resolve(string text) => Service().ResolveAsync(text);

    [Theory]
    [InlineData("CB2 1TN", "CB2", true)]
    [InlineData("cb2", "CB2", false)]
    [InlineData("EC1A 1BB", "EC1A", true)]
    public async Task A_great_britain_postcode_is_answered_from_the_shipped_file_with_no_call(string typed, string district, bool full)
    {
        var found = await Resolve(typed);

        Assert.Equal(VisitorLookupStatus.Found, found.Status);
        Assert.Equal((district, $"Using the {district} area", full), (found.Location!.Label, found.Message, found.WasFullPostcode));
        Assert.Equal(Districts.CentreOf(district), found.Location.Point);
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task A_northern_ireland_postcode_asks_postcodes_io_for_its_district_only()
    {
        var found = await Resolve("BT1 5GS");

        Assert.Equal(("BT1", new GeoPoint(54.599779833333315, -5.9285096693989)), (found.Location!.Label, found.Location.Point));
        Assert.Equal(["https://api.postcodes.io/outcodes/BT1"], _http.Requests);
        Assert.Equal(VisitorLookupStatus.NotFound, (await Resolve("BT99")).Status);
    }

    [Fact]
    public async Task A_district_with_no_location_is_not_found()
    {
        var missing = await Resolve("ZZ9 9ZZ");

        Assert.Equal(VisitorLookupStatus.NotFound, missing.Status);
        Assert.Contains("the ZZ9 area", missing.Message);
        Assert.Empty(_http.Requests);
    }

    [Theory]
    [InlineData("Cambridge", "Cambridge", 52.2)]          // the city inside the Cambridge district, not the Norfolk hamlet
    [InlineData("newport", "Newport, Wales", 51.58)]             // the Welsh city's district, as for adverts
    [InlineData("Richmond", "Richmond", 54.40)]           // the North Yorkshire town; Richmond upon Thames is its own district
    [InlineData("Elmbridge", "Elmbridge", 51.36)]         // a council district with no town of its name: its centre
    [InlineData("Belfast", "Belfast", 54.59)]             // a district: Northern Ireland towns aren't in the place search
    public async Task A_town_city_or_district_is_found_under_the_advert_rules(string typed, string label, double latitude)
    {
        var found = await Resolve(typed);

        Assert.Equal(VisitorLookupStatus.Found, found.Status);
        Assert.Equal(label, found.Location!.Label);
        Assert.Equal($"Using {label}", found.Message);
        Assert.Equal(latitude, found.Location.Point.Latitude, 1);
    }

    [Fact]
    public async Task A_reviewed_correction_or_a_place_the_adverts_already_use_needs_no_call()
    {
        Db.PlaceLocations.Add(new PlaceLocationRecord { Key = "testbury", Name = "Testbury", Latitude = 51.0, Longitude = -1.0, Outcome = PlaceOutcome.Town, Version = "v", CheckedAt = Now });
        await Db.SaveChangesAsync();

        var hull = await Resolve("Hull");
        var stored = await Resolve("testbury");

        Assert.Equal(("Hull", Reference.CorrectionFor("Hull")!.Point), (hull.Location!.Label, hull.Location.Point));
        Assert.Equal(("Testbury", new GeoPoint(51.0, -1.0)), (stored.Location!.Label, stored.Location.Point));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Two_towns_of_one_name_give_choices_even_where_the_advert_rules_give_up()
    {
        var royston = await Resolve("Royston");   // its correction says "no place" for adverts: a visitor gets choices

        Assert.Equal(VisitorLookupStatus.Choose, royston.Status);
        Assert.Contains("more than one Royston", royston.Message);
        Assert.Contains("Royston, Hertfordshire", royston.Choices);
        Assert.Contains("Royston, Barnsley", royston.Choices);
        Assert.InRange(royston.Choices.Count, 2, VisitorLookup.MaxChoices);
    }

    [Fact]
    public async Task A_name_with_its_area_picks_the_place_of_that_name_there()
    {
        var island = await Resolve("Newport, Isle of Wight");
        var shropshire = await Resolve("Newport, Telford and Wrekin");
        var nowhere = await Resolve("Newport, Cornwall and Devon");

        Assert.Equal(("Newport, Isle of Wight", 50.7), (island.Location!.Label, Math.Round(island.Location.Point.Latitude, 1)));
        Assert.Equal("Newport, Telford and Wrekin", shropshire.Location!.Label);
        Assert.NotEqual(island.Location.Point, shropshire.Location.Point);
        Assert.Equal(VisitorLookupStatus.NotFound, nowhere.Status);
    }

    [Fact]
    public async Task A_place_recorded_under_its_welsh_name_is_labelled_with_the_name_the_visitor_used()
    {
        var city = await Resolve("Newport");
        var pembrokeshire = await Resolve("Newport, Sir Benfro - Pembrokeshire");
        var welsh = await Resolve("Casnewydd");

        Assert.Equal(("Newport, Wales", 51.59), (city.Location!.Label, Math.Round(city.Location.Point.Latitude, 2)));   // #70
        Assert.Equal("Newport, Sir Benfro - Pembrokeshire", pembrokeshire.Location!.Label);
        Assert.Equal(52.02, Math.Round(pembrokeshire.Location.Point.Latitude, 2));
        Assert.Equal(VisitorLookupStatus.NotFound, welsh.Status);   // not recorded: the search would answer it
    }

    [Fact]
    public async Task Every_label_given_out_resolves_back_to_the_same_place()
    {
        _options.VisitorLookupsPerVisitorPerMinute = 600;   // 18 lookups in a row: this is about labels, not limits
        var labels = new List<string>();
        foreach (var typed in new[] { "Cambridge", "newport", "Richmond", "Elmbridge", "Belfast", "Hull", "CB2 1TN", "ec1a", "BT1", "Farnham", "St. Albans", "Chester Le Street", "Ashford", "Sutton",
                     "Newport, Isle of Wight", "Newport, Telford and Wrekin", "Newport, Sir Benfro - Pembrokeshire", "Newport, Casnewydd - Newport", "Newport, Wales" })
            labels.Add((await Resolve(typed)).Location?.Label ?? $"(not found: {typed})");
        labels.AddRange((await Resolve("Royston")).Choices);
        Assert.DoesNotContain(labels, l => l.StartsWith("(not found", StringComparison.Ordinal));
        Assert.Equal(21, labels.Count);   // 19 typed, and the 2 Royston choices

        foreach (var label in labels)
        {
            var first = await Fresh().ResolveAsync(label);
            Assert.True(first.Found, $"{label}: {first.Status} {first.Message}");
            var again = await Fresh().ResolveAsync(first.Location!.Label);
            Assert.Equal((label, first.Location.Point), (again.Location!.Label, again.Location.Point));
        }

        // A fresh cache each time, so the second lookup really goes through the rules again.
        VisitorLocationService Fresh() => new(Districts, Reference,
            new PlaceSearchClient(new HttpClient(_http), _logs.For<PlaceSearchClient>()) { PauseBetweenCalls = TimeSpan.Zero },
            new PostcodeDistrictClient(new HttpClient(_http), _logs.For<PostcodeDistrictClient>()),
            new VisitorLookupCache(), new VisitorCallBudget(_clock, Options.Create(new RoleRadarOptions { VisitorLookupsPerMinute = 600, VisitorLookupsPerVisitorPerMinute = 600 })),
            Scopes(), _logs.For<VisitorLocationService>());
    }

    [Theory]
    [InlineData("Gloucestershire", VisitorLookupStatus.TooBroad, "too large an area")]
    [InlineData("North Yorkshire", VisitorLookupStatus.TooBroad, "too large an area")]   // a district too large to measure from
    [InlineData("Qwertyville", VisitorLookupStatus.NotFound, "couldn't find \"Qwertyville\"")]
    [InlineData("", VisitorLookupStatus.Invalid, "Enter a UK town")]
    public async Task Other_answers_come_with_words_for_the_visitor(string typed, VisitorLookupStatus status, string says)
    {
        var answer = await Resolve(typed);

        Assert.Equal(status, answer.Status);
        Assert.Contains(says, answer.Message);
        Assert.Null(answer.Location);
    }

    [Fact]
    public async Task Successful_lookups_are_kept_and_failures_are_not()
    {
        _http.Fail = true;
        Assert.Equal(VisitorLookupStatus.Unavailable, (await Resolve(Searched)).Status);
        _http.Fail = false;

        Assert.True((await Resolve(Searched)).Found);
        Assert.True((await Resolve(Searched.ToLowerInvariant())).Found);
        Assert.Equal(2, _http.Requests.Count);   // the failure, then one search: the third answer came from the cache
        Assert.Equal(1, _cache.Count);
    }

    [Fact]
    public void The_cache_holds_at_most_its_limit()
    {
        for (var i = 0; i < VisitorLookupCache.MaxEntries + 50; i++)
            _cache.Set($"name:{i}", new VisitorLocation($"Place {i}", new(51, 0), false));

        Assert.InRange(_cache.Count, 1, VisitorLookupCache.MaxEntries);
    }

    [Fact]
    public async Task Past_the_call_limit_a_visitor_is_asked_to_try_again_but_local_answers_still_work()
    {
        _options.VisitorLookupsPerMinute = 2;
        Assert.True((await Resolve(Searched)).Found);
        Assert.True((await Resolve("Richmond")).Found);

        var busy = await Resolve("Royston");
        Assert.Equal(VisitorLookupStatus.Busy, busy.Status);
        Assert.Contains("busy", busy.Message);
        Assert.True((await Resolve("CB2 1TN")).Found);     // the shipped file
        Assert.True((await Resolve("Hull")).Found);        // a correction
        Assert.True((await Resolve(Searched)).Found);     // the cache
        Assert.Equal("Elmbridge", (await Resolve("Elmbridge")).Location!.Label);   // a district's centre, from the file
        Assert.Equal(2, _http.Requests.Count);

        _clock.Now += TimeSpan.FromMinutes(1);
        Assert.Equal(VisitorLookupStatus.Choose, (await Resolve("Royston")).Status);
    }

    [Fact]
    public async Task A_full_postcode_never_reaches_a_request_a_log_or_an_answer()
    {
        var typed = new[] { "CB2 1TN", "BT1 5GS", "ZZ9 9ZZ", "SW1A 1AA" };
        var answers = new List<VisitorLookup>();
        foreach (var postcode in typed) answers.Add(await Resolve(postcode));

        var everything = string.Join("\n", _http.Requests.Concat(_logs.Entries.Select(e => e.Message))
            .Concat(answers.Select(a => $"{a.Message} {a.Location?.Label} {a.Location?.Description} {string.Join(",", a.Choices)}")));
        foreach (var postcode in typed)
        {
            Assert.DoesNotContain(postcode, everything, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(postcode.Replace(" ", ""), everything, StringComparison.OrdinalIgnoreCase);
        }
        Assert.All(answers, a => Assert.True(a.WasFullPostcode));
    }

    [Fact]
    public async Task A_name_shared_by_several_towns_is_labelled_with_its_area_and_leads_back_to_the_same_place()
    {
        // #70: "Using Newport, Wales" rather than "Using Newport". Wales has two Newports, but "Newport, Wales" picks the
        // city, the larger, as the bare name does; the Pembrokeshire town keeps its own label.
        var bare = await Resolve("Newport");
        var back = await Resolve("Newport, Wales");

        Assert.Equal("Newport, Wales", bare.Location!.Label);
        Assert.Equal(("Newport, Wales", bare.Location.Point), (back.Location!.Label, back.Location.Point));
        Assert.Equal("Using Newport, Wales", bare.Message);
    }

    [Fact]
    public async Task A_name_no_other_town_shares_keeps_its_plain_label() =>
        Assert.Equal("Cambridge", (await Resolve("Cambridge")).Location!.Label);

    [Fact]
    public async Task A_stored_place_sharing_its_name_is_labelled_from_one_search_and_otherwise_answered_as_stored()
    {
        // Stored places (the adverts' own) answer first. One that shares its name gets its area from a search, kept
        // for a week; one that doesn't is answered with no call. Without a search the stored answer still stands.
        Db.PlaceLocations.AddRange(
            new PlaceLocationRecord { Key = "newport", Name = "Newport", Latitude = 51.58790249835841, Longitude = -2.996742137027374, Outcome = PlaceOutcome.Town, SharesNameWith = 12, Version = "v", CheckedAt = Now },
            new PlaceLocationRecord { Key = "testbury", Name = "Testbury", Latitude = 51.0, Longitude = -1.0, Outcome = PlaceOutcome.Town, Version = "v", CheckedAt = Now });
        await Db.SaveChangesAsync();
        _options.VisitorLookupsPerMinute = 1;

        Assert.Equal("Testbury", (await Resolve("Testbury")).Location!.Label);
        Assert.Empty(_http.Requests);
        var city = await Resolve("Newport");
        Assert.Equal(("Newport, Wales", new GeoPoint(51.58790249835841, -2.996742137027374)), (city.Location!.Label, city.Location.Point));
        Assert.Single(_http.Requests);

        var noSearch = await new VisitorLocationService(Districts, Reference,
            new PlaceSearchClient(new HttpClient(_http), _logs.For<PlaceSearchClient>()) { PauseBetweenCalls = TimeSpan.Zero },
            new PostcodeDistrictClient(new HttpClient(_http), _logs.For<PostcodeDistrictClient>()),
            new VisitorLookupCache(), Budget, Scopes(), _logs.For<VisitorLocationService>()).ResolveAsync("Newport");
        Assert.Equal("Newport", noSearch.Location!.Label);   // the shared allowance is used up: answered as stored
    }

    [Fact]
    public async Task The_search_for_a_shared_names_area_counts_against_the_visitors_own_limit()
    {
        Db.PlaceLocations.Add(new PlaceLocationRecord { Key = "newport", Name = "Newport", Latitude = 51.58790249835841, Longitude = -2.996742137027374, Outcome = PlaceOutcome.Town, SharesNameWith = 12, Version = "v", CheckedAt = Now });
        await Db.SaveChangesAsync();
        _options.VisitorLookupsPerVisitorPerMinute = 1;

        Assert.Equal("Newport, Wales", (await Service("a").ResolveAsync("Newport")).Location!.Label);   // the one call
        Assert.Equal(VisitorLookupStatus.Busy, (await Service("a").ResolveAsync("Nowhere One")).Status);
    }

    [Fact]
    public async Task A_name_postcodes_io_doesnt_know_is_asked_about_once_in_ten_minutes()
    {
        // #63: "not found" from postcodes.io is remembered briefly, so repeating a made-up name costs one call.
        Assert.Equal(VisitorLookupStatus.NotFound, (await Resolve("Nowhereville")).Status);
        Assert.Equal(VisitorLookupStatus.NotFound, (await Resolve("nowhereville")).Status);
        Assert.Equal(VisitorLookupStatus.NotFound, (await Resolve("BT99")).Status);
        Assert.Equal(VisitorLookupStatus.NotFound, (await Resolve("BT99")).Status);
        Assert.Equal(2, _http.Requests.Count);

        _clock.Now += VisitorLookupCache.KeepMissingFor;
        Assert.Equal(VisitorLookupStatus.NotFound, (await Resolve("Nowhereville")).Status);
        Assert.Equal(3, _http.Requests.Count);
    }

    [Fact]
    public async Task Failures_are_never_remembered_as_not_found()
    {
        _http.Fail = true;
        Assert.Equal(VisitorLookupStatus.Unavailable, (await Resolve("Nowhereville")).Status);
        _http.Fail = false;
        Assert.Equal(VisitorLookupStatus.NotFound, (await Resolve("Nowhereville")).Status);
        Assert.Equal(2, _http.Requests.Count);
    }

    [Fact]
    public async Task One_visitor_past_their_own_limit_is_asked_to_wait_while_others_still_get_answers()
    {
        // #63: one client can't use up the allowance everyone shares.
        _options.VisitorLookupsPerVisitorPerMinute = 2;
        Assert.NotEqual(VisitorLookupStatus.Busy, (await Service("a").ResolveAsync("Nowhere One")).Status);
        Assert.NotEqual(VisitorLookupStatus.Busy, (await Service("a").ResolveAsync("Nowhere Two")).Status);
        Assert.Equal(VisitorLookupStatus.Busy, (await Service("a").ResolveAsync("Nowhere Three")).Status);
        Assert.True((await Service("a").ResolveAsync("Hull")).Found);          // local answers stay unlimited
        Assert.True((await Service("b").ResolveAsync(Searched)).Found);        // someone else is unaffected

        _clock.Now += TimeSpan.FromMinutes(1);
        Assert.NotEqual(VisitorLookupStatus.Busy, (await Service("a").ResolveAsync("Nowhere Three")).Status);
    }

    [Fact]
    public async Task A_visitor_refused_by_their_own_limit_doesnt_use_the_shared_allowance()
    {
        _options.VisitorLookupsPerMinute = 2;
        _options.VisitorLookupsPerVisitorPerMinute = 1;
        await Service("a").ResolveAsync("Nowhere One");
        Assert.Equal(VisitorLookupStatus.Busy, (await Service("a").ResolveAsync("Nowhere Two")).Status);
        Assert.True((await Service("b").ResolveAsync(Searched)).Found);
    }

    public void Dispose()
    {
        _cache.Dispose();
        _store.Dispose();
    }

    /// <summary>postcodes.io as recorded: place searches from the fixture, BT1 as above, any other district unknown.</summary>
    private sealed class FakePostcodesIo : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        public bool Fail { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            lock (Requests) Requests.Add(url);
            if (Fail) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            if (request.RequestUri.AbsolutePath.StartsWith("/outcodes/", StringComparison.Ordinal))
                return Task.FromResult(request.RequestUri.AbsolutePath == "/outcodes/BT1"
                    ? Json(Bt1)
                    : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"status":404,"error":"Outcode not found"}""") });
            // postcodes.io ignores case and punctuation ("Chester-le-Street" finds "Chester Le Street", checked live
            // 2026-12-14): so does this.
            var q = Uri.UnescapeDataString(request.RequestUri.Query.Split("q=")[1]);
            var recorded = Recorded.EnumerateObject().FirstOrDefault(r => PlaceLocator.Key(r.Name) == PlaceLocator.Key(q));
            return Task.FromResult(Json(recorded.Value.ValueKind == JsonValueKind.Object ? recorded.Value.GetRawText() : """{"status":200,"result":null}"""));
        }

        private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };
    }
}
