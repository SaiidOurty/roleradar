using System.Text.Json;
using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>
/// The rules that give a place name coordinates, run on real postcodes.io answers recorded for names that trip up a naive
/// lookup (Fixtures/postcodes-io-places.json). A wrong place is worse than none, so anything unclear stays unlocated.
/// </summary>
public sealed class PlaceLocatorTests
{
    private static readonly Dictionary<string, IReadOnlyList<PlaceCandidate>> Recorded = LoadRecorded();

    // Council districts as the ONS lists them, with real centres and areas (km²).
    private static readonly Dictionary<string, UkDistrict> Districts = new UkDistrict[]
    {
        new("E07000105", "Ashford", new(51.1310, 0.8234), 583.6),
        new("E07000207", "Elmbridge", new(51.3610, -0.3944), 95.5),
        new("E07000216", "Waverley", new(51.1569, -0.6234), 342.2),
        new("E07000092", "Rushmoor", new(51.2782, -0.7681), 39.5),
        new("E09000029", "Sutton", new(51.3576, -0.1723), 44.5),
        new("E06000006", "Halton", new(53.3342, -2.6885), 80.4),
        new("W06000022", "Newport", new(51.5823, -2.8977), 191.8),
        new("N09000003", "Belfast", new(54.5985, -5.9253), 137.8),
        new("E06000065", "North Yorkshire", new(54.0937, -1.5503), 8051.1),
        new("E07000008", "Cambridge", new(52.2002, 0.1264), 40.3),
        new("E08000035", "Leeds", new(53.8227, -1.5074), 550.6),
        new("E06000043", "Brighton and Hove", new(50.8465, -0.1508), 85.6),
        new("S12000049", "Glasgow City", new(55.8765, -4.2148), 178.5),
    }.ToDictionary(d => PlaceLocator.DistrictKey(d.Name));

    private static PlaceMatch Locate(string name, PlaceCorrection? correction = null) =>
        PlaceLocator.Locate(name, correction, Districts.GetValueOrDefault(PlaceLocator.DistrictKey(name)),
            Recorded.GetValueOrDefault(name) ?? []);

    [Theory]
    [InlineData("Cambridge", 52.2, 0.12)]    // not the suburb of Leeds or the village in Gloucestershire
    [InlineData("Oxford", 51.75, -1.26)]     // not the suburb of Stoke-on-Trent
    [InlineData("Luton", 51.88, -0.42)]      // not the hamlets in Devon
    [InlineData("Sunderland", 54.9, -1.38)]  // not the hamlet in Cumberland
    [InlineData("Farnham", 51.21, -0.8)]     // the Surrey town, not one of four villages
    [InlineData("Leeds", 53.8, -1.55)]       // the city, not the district centre or the village in Kent
    [InlineData("Ashford", 51.15, 0.87)]     // a district: its own town (Kent), not the Surrey one
    [InlineData("Newport", 51.59, -3.0)]     // a district: the Welsh city (listed as Casnewydd), not the Isle of Wight or Shropshire towns
    [InlineData("Chester Le Street", 54.86, -1.57)]   // hyphens and case don't matter
    [InlineData("St. Albans", 51.75, -0.34)]          // nor "St." against "St"
    public void A_city_or_town_gets_its_own_coordinates(string name, double latitude, double longitude)
    {
        var match = Locate(name);

        Assert.Equal(PlaceOutcome.Town, match.Outcome);
        Assert.Equal(latitude, match.Point!.Value.Latitude, 1);
        Assert.Equal(longitude, match.Point!.Value.Longitude, 1);
    }

    [Theory]
    [InlineData("Elmbridge")]   // villages of that name in Gloucester and Wychavon don't count
    [InlineData("Waverley")]
    [InlineData("Rushmoor")]
    [InlineData("Sutton")]      // ninety-odd villages called Sutton, none of them the London borough
    [InlineData("Halton")]
    [InlineData("Belfast")]     // Northern Ireland isn't in the place data at all
    public void A_council_district_with_no_town_of_its_name_inside_it_gets_the_district_centre(string name)
    {
        var match = Locate(name);

        Assert.Equal(PlaceOutcome.District, match.Outcome);
        Assert.Equal(Districts[PlaceLocator.DistrictKey(name)].Centre, match.Point);
    }

    [Fact]
    public void A_district_named_differently_by_the_ons_still_finds_its_town()
    {
        // The ONS says "Glasgow City"; job boards and UkPlace say "Glasgow".
        var glasgow = new PlaceCandidate("Glasgow", null, "City", null, "Glasgow City", new(55.86, -4.25));

        var match = PlaceLocator.Locate("Glasgow", null, Districts[PlaceLocator.DistrictKey("Glasgow")], [glasgow]);

        Assert.Equal((PlaceOutcome.Town, glasgow.Point), (match.Outcome, match.Point));
    }

    [Fact]
    public void A_district_too_large_for_its_centre_to_mean_anything_gets_no_coordinates()
    {
        var match = PlaceLocator.Locate("North Yorkshire", null, Districts[PlaceLocator.DistrictKey("North Yorkshire")], []);

        Assert.Equal((PlaceOutcome.DistrictTooLarge, null), (match.Outcome, match.Point));
    }

    [Fact]
    public void A_town_chosen_while_other_places_share_its_name_says_how_many_so_a_person_can_review_it()
    {
        // Farnham, Surrey is the only town of the name, but villages in Dorset, Suffolk, Essex and North Yorkshire share it:
        // the town is still chosen (no change to which names get coordinates), and the four others are counted.
        var farnham = Locate("Farnham");

        Assert.Equal((PlaceOutcome.Town, 4), (farnham.Outcome, farnham.SharesNameWith));
        Assert.Contains("Village in Dorset", farnham.Alternatives);
        Assert.Equal(0, Locate("Cambridge").SharesNameWith);   // a council district: the ONS list confirms it
        Assert.Equal(0, Locate("Chester Le Street").SharesNameWith);   // the only place of the name
        Assert.Equal(0, Locate("Farnham", new PlaceCorrection("Farnham", new(51.21, -0.8), "Farnham, Surrey", "evidence")).SharesNameWith);
        Assert.Equal(0, Locate("Royston").SharesNameWith);   // ambiguous: no coordinates, nothing to review here
    }

    [Fact]
    public void Two_towns_of_the_same_name_are_ambiguous_and_get_no_coordinates()
    {
        // Royston, Hertfordshire and Royston, Barnsley are both towns.
        Assert.Equal((PlaceOutcome.Ambiguous, null), (Locate("Royston").Outcome, Locate("Royston").Point));
    }

    [Theory]
    [InlineData("Brighton")]    // only an "other settlement" in Brighton and Hove, plus a hamlet in Cornwall
    [InlineData("Romford")]     // only an "other settlement" in Havering, plus suburbs in Dorset and Kent
    [InlineData("Newcastle")]   // suburbs and villages; which Newcastle an advert means needs a person to decide
    [InlineData("Newark")]      // a hamlet in Orkney and a suburb of Peterborough, not Newark-on-Trent
    [InlineData("Saltley")]     // right (a suburb of Birmingham), but only a person can tell that from a single small match
    public void A_name_matching_only_villages_suburbs_or_hamlets_needs_review_instead_of_a_guess(string name)
    {
        var match = Locate(name);

        Assert.Equal((PlaceOutcome.NeedsReview, null), (match.Outcome, match.Point));
    }

    [Theory]
    [InlineData("Gloucestershire")]
    [InlineData("South West England")]
    [InlineData("West Midlands")]
    [InlineData("Tyne and Wear")]
    [InlineData("United Kingdom")]
    public void A_county_region_or_country_is_too_broad_for_coordinates(string name)
    {
        Assert.False(PlaceLocator.NeedsSearch(name, null, null));
        Assert.Equal((PlaceOutcome.TooBroad, null), (Locate(name).Outcome, Locate(name).Point));
    }

    [Fact]
    public void A_name_nobody_knows_is_not_found()
    {
        Assert.Equal((PlaceOutcome.NotFound, null), (Locate("Switzerland").Outcome, Locate("Switzerland").Point));
    }

    [Fact]
    public void A_reviewed_correction_wins_and_needs_no_search()
    {
        var royston = new PlaceCorrection("Royston", new(52.0486, -0.0244), "Royston, Hertfordshire", "Adverts give SG8 postcodes");

        Assert.False(PlaceLocator.NeedsSearch("Royston", royston, null));
        Assert.Equal((PlaceOutcome.Corrected, royston.Point), (Locate("Royston", royston).Outcome, Locate("Royston", royston).Point));
    }

    [Fact]
    public void A_reviewed_decision_can_also_be_that_a_name_gets_no_coordinates()
    {
        // Alford, Aberdeenshire is the only town of the name, but the adverts mean Alford, Lincolnshire; where a person
        // can't tell at all (Normanton), they record that the name stays unplaced, which the rules alone wouldn't do.
        var normanton = new PlaceCorrection("Normanton", null, "Wakefield town or a Derby suburb", "No county in the advert");

        var match = PlaceLocator.Locate("Normanton", normanton, null, [new("Normanton", null, "Town", null, "Wakefield", new(53.7, -1.42))]);

        Assert.Equal((PlaceOutcome.ReviewedNoPlace, null), (match.Outcome, match.Point));
        Assert.True(match.Reviewed);
    }

    [Fact]
    public void Stored_coordinates_are_only_replaced_by_a_person_or_by_something_at_least_as_trustworthy()
    {
        var town = PlaceMatch.Town(new(51.2, -0.8));
        var district = PlaceMatch.District(new(51.1, -0.6));

        Assert.True(town.Replaces(null));
        Assert.True(town.Replaces(district));
        Assert.True(PlaceMatch.Town(new(51.3, -0.8)).Replaces(town));   // same trust: the newer answer
        Assert.False(district.Replaces(town));
        Assert.False(PlaceMatch.Unlocated(PlaceOutcome.Ambiguous).Replaces(town));
        Assert.False(PlaceMatch.Unlocated(PlaceOutcome.NotFound).Replaces(district));
        Assert.False(town.Replaces(PlaceMatch.Corrected(new(52, 0))));
        Assert.True(PlaceMatch.Unlocated(PlaceOutcome.NotFound).Replaces(PlaceMatch.Unlocated(PlaceOutcome.NeedsReview)));
        Assert.True(PlaceMatch.Unlocated(PlaceOutcome.ReviewedNoPlace).Replaces(town));   // a person's "no" wins
        Assert.True(PlaceMatch.Corrected(new(53.26, 0.18)).Replaces(town));
    }

    [Fact]
    public void Names_are_compared_ignoring_case_dots_hyphens_apostrophes_and_ampersands()
    {
        Assert.Equal(PlaceLocator.Key("Newcastle upon Tyne"), PlaceLocator.Key("Newcastle Upon Tyne"));
        Assert.Equal(PlaceLocator.Key("St Albans"), PlaceLocator.Key("St. Albans"));
        Assert.Equal(PlaceLocator.Key("Chester-le-Street"), PlaceLocator.Key("Chester Le Street"));
        Assert.Equal(PlaceLocator.Key("King's Lynn"), PlaceLocator.Key("Kings Lynn"));
        Assert.Equal(PlaceLocator.DistrictKey("Bath and North East Somerset"), PlaceLocator.DistrictKey("Bath & North East Somerset"));
        Assert.Equal(PlaceLocator.DistrictKey("Bristol, City of"), PlaceLocator.DistrictKey("Bristol"));
        Assert.Equal(PlaceLocator.DistrictKey("The City of Brighton and Hove"), PlaceLocator.DistrictKey("Brighton and Hove"));
        Assert.Equal(PlaceLocator.DistrictKey("Gwynedd - Gwynedd"), PlaceLocator.DistrictKey("Gwynedd"));
    }

    [Fact]
    public void Only_located_results_count_and_a_correction_outranks_a_town_which_outranks_a_district()
    {
        Assert.True(PlaceMatch.Corrected(new(1, 1)).Confidence > PlaceMatch.Town(new(1, 1)).Confidence);
        Assert.True(PlaceMatch.Town(new(1, 1)).Confidence > PlaceMatch.District(new(1, 1)).Confidence);
        Assert.True(PlaceMatch.District(new(1, 1)).Confidence > PlaceMatch.Unlocated(PlaceOutcome.Ambiguous).Confidence);
        Assert.False(PlaceMatch.Unlocated(PlaceOutcome.NeedsReview).Located);
    }

    /// <summary>The recorded answers, as the rules see them.</summary>
    private static Dictionary<string, IReadOnlyList<PlaceCandidate>> LoadRecorded()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "postcodes-io-places.json")));
        return doc.RootElement.GetProperty("responses").EnumerateObject().ToDictionary(
            p => p.Name,
            p => (IReadOnlyList<PlaceCandidate>)p.Value.GetProperty("result").EnumerateArray().Select(r => new PlaceCandidate(
                r.GetProperty("name_1").GetString()!, Str(r, "name_2"), r.GetProperty("local_type").GetString()!,
                Str(r, "district_borough"), Str(r, "county_unitary"),
                new(r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble()))).ToList());
    }

    private static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
