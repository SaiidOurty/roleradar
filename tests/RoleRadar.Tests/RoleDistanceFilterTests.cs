using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Filtering and sorting roles by straight-line distance from a visitor's place (#39).</summary>
public class RoleDistanceFilterTests
{
    private static readonly Dictionary<string, GeoPoint> Points = new()
    {
        ["cambridge"] = new(52.2053, 0.1218),
        ["peterborough"] = new(52.5695, -0.2405),   // about 29 miles from Cambridge
        ["london"] = new(51.5155, -0.0922),         // about 49 miles
        ["leeds"] = new(53.7997, -1.5492),          // about 133 miles
    };

    private static GeoPoint? PointOf(string place) => Points.TryGetValue(PlaceLocator.Key(place), out var point) ? point : null;

    private static readonly VisitorLocation Cambridge = new("Cambridge", Points["cambridge"], IsPostcodeDistrict: false);

    private static readonly RoleView InCambridge = Role(Listing(title: "Cambridge Developer", location: "Cambridge"));
    private static readonly RoleView InPeterborough = Role(Listing(title: "Peterborough Developer", location: "Peterborough"));
    private static readonly RoleView InLondon = Role(Listing(title: "London Developer", location: "London"));
    private static readonly RoleView InLeedsOrLondon = Role(Listing(title: "Leeds Developer", location: "Leeds"), Listing(title: "Leeds Developer", location: "London"));
    private static readonly RoleView Unlocated = Role(Listing(title: "Royston Developer", location: "Royston"));
    private static readonly RoleView RemoteInLeeds = Role(Listing(title: "Remote Developer", location: "Leeds", description: "Fully remote role. " + CloudPlatformAd));
    private static readonly RoleView[] All = [InCambridge, InPeterborough, InLondon, InLeedsOrLondon, Unlocated, RemoteInLeeds];

    private static List<string> Titles(IEnumerable<RoleView> roles) => roles.Select(r => r.Cluster.Title).ToList();

    [Fact]
    public void The_default_radius_is_25_miles_and_remote_roles_stay_whatever_the_distance()
    {
        var query = new RoleQuery(Near: Cambridge);

        Assert.Equal(25, query.RadiusMiles);
        Assert.Equal(["Cambridge Developer", "Remote Developer"], Titles(query.Apply(All, PointOf)));
    }

    [Theory]
    [InlineData(5, new[] { "Cambridge Developer" })]
    [InlineData(50, new[] { "Cambridge Developer", "Peterborough Developer", "London Developer", "Leeds Developer" })]
    public void A_role_is_as_near_as_its_nearest_located_place(int radius, string[] titles)
    {
        var located = new RoleQuery(Near: Cambridge, Radius: radius, IncludeRemote: false).Apply(All, PointOf);

        Assert.Equal(titles, Titles(located));
        var leedsOrLondon = new RoleQuery(Near: Cambridge).DistanceTo(InLeedsOrLondon, PointOf)!;
        Assert.Equal(("London", 49), (leedsOrLondon.Place, leedsOrLondon.RoundedMiles));
    }

    [Fact]
    public void A_remote_role_has_no_distance_even_when_its_place_is_located()
    {
        Assert.NotNull(PointOf("Leeds"));
        Assert.Null(new RoleQuery(Near: Cambridge).DistanceTo(RemoteInLeeds, PointOf));
    }

    [Fact]
    public void Remote_roles_can_be_left_out()
    {
        var query = new RoleQuery(Near: Cambridge, Radius: 100, IncludeRemote: false);

        Assert.DoesNotContain("Remote Developer", Titles(query.Apply(All, PointOf)));
    }

    [Fact]
    public void Roles_with_no_located_place_are_counted_and_can_be_included()
    {
        var query = new RoleQuery(Near: Cambridge);

        Assert.DoesNotContain("Royston Developer", Titles(query.Apply(All, PointOf)));
        Assert.Equal(1, query.UnlocatedLeftOut(All, PointOf));
        Assert.Contains("Royston Developer", Titles((query with { IncludeUnlocated = true }).Apply(All, PointOf)));
        Assert.Equal(0, (query with { IncludeUnlocated = true }).UnlocatedLeftOut(All, PointOf));
        Assert.Equal(0, new RoleQuery(Near: Cambridge, Q: "Python").UnlocatedLeftOut(All, PointOf));   // other filters apply first
    }

    [Fact]
    public void Nearest_first_puts_located_roles_by_distance_then_remote_then_unlocated()
    {
        var query = new RoleQuery(Near: Cambridge, Radius: 100, IncludeUnlocated: true);

        Assert.Equal(["Cambridge Developer", "Peterborough Developer", "London Developer", "Leeds Developer", "Remote Developer", "Royston Developer"],
            Titles(query.NearestFirst(query.Apply(All, PointOf), PointOf)));
    }

    [Fact]
    public void Without_a_location_nothing_is_filtered_by_distance_and_no_places_are_needed()
    {
        Assert.Equal(All.Length, new RoleQuery().Apply(All).Count());
        Assert.Null(new RoleQuery().DistanceTo(InCambridge, PointOf));
        Assert.Throws<ArgumentNullException>(() => new RoleQuery(Near: Cambridge).Apply(All).ToList());
    }

    [Theory]
    [InlineData(0.4, "under 1 mile")]
    [InlineData(1.4, "about 1 mile")]
    [InlineData(1.5, "about 2 miles")]
    [InlineData(48.6, "about 49 miles")]
    public void Distances_are_rounded_to_the_mile_and_say_about(double miles, string text) =>
        Assert.Equal(text, new RoleDistance("Cambridge", miles).Text);

    [Fact]
    public void Links_carry_the_location_label_and_the_distance_choices_only()
    {
        var district = new VisitorLocation("CB2", Points["cambridge"], IsPostcodeDistrict: true);
        var island = new VisitorLocation("Newport, Isle of Wight", new(50.7, -1.29), IsPostcodeDistrict: false);

        Assert.Equal("category=all&near=CB2&radius=25", new RoleQuery(Near: district).ToQueryString());
        Assert.Equal("category=all&near=Newport%2C%20Isle%20of%20Wight&radius=10&remote=false&unlocated=true",
            new RoleQuery(Near: island, Radius: 10, IncludeRemote: false, IncludeUnlocated: true).ToQueryString());
        Assert.Equal("category=all", new RoleQuery(Radius: 10, IncludeRemote: false).ToQueryString());
    }
}
