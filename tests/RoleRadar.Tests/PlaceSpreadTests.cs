using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>One advertiser listing a role in 10 or more places (#81).</summary>
public class PlaceSpreadTests
{
    private static readonly GeoPoint CityOfLondon = new(51.5155, -0.0922);

    /// <summary>Towns due north of Cambridge, <paramref name="km"/> apart.</summary>
    private static Dictionary<string, GeoPoint> TownsApart(int count, double km) =>
        Enumerable.Range(0, count).ToDictionary(i => $"Town{(char)('A' + i)}", i => new GeoPoint(52.2 + i * km / 111.2, 0.12),
            StringComparer.OrdinalIgnoreCase);

    private static Func<string, GeoPoint?> Locate(IReadOnlyDictionary<string, GeoPoint> places) =>
        name => places.TryGetValue(name, out var point) ? point : null;

    private static JobListing[] Adverts(string company, IEnumerable<string> places) =>
        places.Select(p => Listing(".NET Developer", company, PosterType.Agency, p, null, null, CloudPlatformAd)).ToArray();

    [Fact]
    public void A_chain_of_towns_each_within_10_km_of_the_next_still_counts_as_several_places()
    {
        var towns = TownsApart(4, 8);   // 0, 8, 16 and 24 km: A counts, B is near A, C is 16 km from A, D is near C

        Assert.Equal(2, PlaceSpread.Count(towns.Keys, Locate(towns)));
    }

    [Fact]
    public void London_the_City_of_London_and_Westminster_are_one_place()
    {
        var places = new Dictionary<string, GeoPoint>
        {
            ["London"] = CityOfLondon, ["City of London"] = CityOfLondon, ["Westminster"] = new(51.4975, -0.1357),
        };

        Assert.Equal(1, PlaceSpread.Count(places.Keys, Locate(places)));
    }

    [Fact]
    public void Places_without_a_location_do_not_count()
    {
        var towns = TownsApart(3, 20);

        Assert.Equal(3, PlaceSpread.Count([.. towns.Keys, "Sydney", "Burwood"], Locate(towns)));
    }

    [Fact]
    public void The_count_does_not_depend_on_the_order_places_are_given_in()
    {
        var towns = TownsApart(6, 7);

        Assert.Equal(PlaceSpread.Count(towns.Keys, Locate(towns)), PlaceSpread.Count(towns.Keys.Reverse(), Locate(towns)));
    }

    [Fact]
    public void One_advertiser_in_ten_places_spreads_the_role()
    {
        var towns = TownsApart(10, 20);
        var role = Cluster(Adverts("ITOL Recruit", towns.Keys));

        var spread = PlaceSpread.Of(role, Locate(towns));

        Assert.Equal(new PlaceSpread("ITOL Recruit", 10), spread);
    }

    [Fact]
    public void Several_advertisers_covering_ten_places_between_them_do_not()
    {
        var towns = TownsApart(12, 20);
        var role = Cluster([.. Adverts("Acme Recruitment", towns.Keys.Take(6)), .. Adverts("Bluefin Recruitment", towns.Keys.Skip(6))]);

        Assert.Null(PlaceSpread.Of(role, Locate(towns)));
        Assert.Null(PlaceSpread.Of(Cluster(Adverts("ITOL Recruit", towns.Keys.Take(9))), Locate(towns)));
    }

    [Fact]
    public void The_score_loses_ten_points_with_the_reason_shown()
    {
        var towns = TownsApart(10, 20);
        var role = Cluster(Adverts("ITOL Recruit", towns.Keys));

        var plain = SignalScorer.Score(role, Now);
        var spread = SignalScorer.Score(role, Now, spread: PlaceSpread.Of(role, Locate(towns)));

        Assert.Equal(plain.Score - 10, spread.Score);
        var flag = Assert.Single(spread.Flags, f => f.Code == "many-places");
        Assert.Equal(-10, flag.Points);
        Assert.Contains("ITOL Recruit lists this role in 10 places", flag.Message);
        Assert.DoesNotContain(spread.Flags, f => f.Code == "multi-location");
    }

    [Fact]
    public void The_analysis_finds_the_spread_from_the_places_it_is_given()
    {
        var towns = TownsApart(10, 20);

        var snapshot = MarketAnalyzer.Analyze(Adverts("ITOL Recruit", towns.Keys), Now,
            places: towns.ToDictionary(kv => PlaceLocator.Key(kv.Key), kv => kv.Value));

        var role = Assert.Single(snapshot.Roles);
        Assert.Equal(10, role.Spread?.Places);
        Assert.Contains(role.Signal.Flags, f => f.Code == "many-places");
        Assert.NotNull(snapshot.PointOf("TownA"));
    }

    [Fact]
    public void A_spread_role_is_left_out_of_near_me_results_and_not_counted_as_unlocated()
    {
        var towns = TownsApart(10, 20);
        var role = Role(Cluster(Adverts("ITOL Recruit", towns.Keys))) with { Spread = new PlaceSpread("ITOL Recruit", 10) };
        var query = new RoleQuery(Near: new VisitorLocation("TownA", towns["TownA"], IsPostcodeDistrict: false), Radius: 25, IncludeUnlocated: true);

        Assert.Empty(query.Apply([role], Locate(towns)));
        Assert.Null(query.DistanceTo(role, Locate(towns)));
        Assert.Equal(0, (query with { IncludeUnlocated = false }).UnlocatedLeftOut([role], Locate(towns)));
    }

    [Fact]
    public void Pay_by_region_leaves_spread_roles_out()
    {
        var towns = TownsApart(10, 20);
        var spread = Enumerable.Range(0, Pay.MinimumSample)
            .Select(_ => Role(Cluster(Adverts("ITOL Recruit", towns.Keys).Select(l => { l.SalaryMin = 30_000; l.SalaryMax = 30_000; return l; }).ToArray())))
            .ToList();

        Assert.Empty(Insights.SalaryByRegion(spread, _ => "London"));   // even when every place is in one region
    }

    [Fact]
    public void The_place_line_says_how_many_places()
    {
        var towns = TownsApart(12, 20);
        var role = Role(Cluster(Adverts("ITOL Recruit", towns.Keys))) with { Spread = new PlaceSpread("ITOL Recruit", 12) };

        Assert.Equal("Advertised in 12 places", UiFormat.PlaceLine(role, measured: false, null));
        Assert.Equal("Advertised in 12 places", UiFormat.PlaceLine(role, measured: true, null));
        Assert.Equal("Advertised in 12 places", UiFormat.Places(role));
    }
}
