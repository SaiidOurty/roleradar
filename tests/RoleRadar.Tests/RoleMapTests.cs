using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>F1.4 (#88): the map's places, built from the list the page already filtered.</summary>
public class RoleMapTests
{
    private static readonly Dictionary<string, GeoPoint> Towns = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Leeds"] = new(53.8, -1.55),
        ["York"] = new(53.96, -1.08),
        ["London"] = new(51.515, -0.092),
        ["City of London"] = new(51.515, -0.092),   // London's point is the City's
    };

    private static GeoPoint? PointOf(string place) => Towns.TryGetValue(place, out var point) ? point : null;

    private static RoleView At(string location, string description = "Building APIs for a retailer.", string title = ".NET Developer") =>
        Role(Listing(title: title, location: location, description: description));

    [Fact]
    public void Each_located_place_gets_one_marker_with_its_role_count()
    {
        var map = RoleMap.From([At("Leeds"), At("Leeds", title: "C# Developer"), At("York")], PointOf);

        Assert.Equal([("Leeds", 2), ("York", 1)], map.Places.Select(p => (p.Name, p.Roles.Count)));
        Assert.Equal(3, map.RolesShown);
    }

    [Fact]
    public void A_role_in_several_places_is_counted_at_each_and_once_overall()
    {
        var both = Role(Cluster(Listing(location: "Leeds"), Listing(company: "Bluefin Recruitment", location: "York")));

        var map = RoleMap.From([both], PointOf);

        Assert.Equal(["Leeds", "York"], map.Places.Select(p => p.Name));
        Assert.All(map.Places, p => Assert.Same(both, Assert.Single(p.Roles)));
        Assert.Equal(1, map.RolesShown);
    }

    [Fact]
    public void Names_at_the_same_point_share_one_marker_and_a_role_counts_once_there()
    {
        var role = Role(Cluster(Listing(location: "London"), Listing(company: "Bluefin Recruitment", location: "City of London")));

        var place = Assert.Single(RoleMap.From([role, At("City of London", title: "C# Developer")], PointOf).Places);

        Assert.Equal(2, place.Roles.Count);
    }

    [Fact]
    public void Remote_unlocated_and_many_place_roles_stay_off_the_map_and_are_counted()
    {
        var spread = At("Leeds") with { Spread = new PlaceSpread("ITOL Recruit", 12) };
        var roles = new[] { At("Leeds"), At("Remote", "Fully remote. Building APIs."), At("Atlantis"), At("Nowhere"), spread };

        var map = RoleMap.From(roles, PointOf);

        Assert.Equal(1, map.RolesShown);
        Assert.Equal(new MapLeftOut(Remote: 1, Unlocated: 2, ManyPlaces: 1), map.LeftOut);
        Assert.Equal(4, map.LeftOut.Total);
    }

    [Fact]
    public void A_places_roles_keep_the_lists_order_and_a_place_is_found_by_its_key()
    {
        var first = At("Leeds", title: "Senior .NET Developer");
        var second = At("Leeds", title: "Junior .NET Developer");

        var map = RoleMap.From([first, second], PointOf);
        var leeds = map.Find(map.Places[0].Key);

        Assert.Equal([first, second], leeds!.Roles);
        Assert.Null(map.Find("no-such-place"));
    }

    [Fact]
    public void The_map_shows_exactly_the_located_roles_the_filters_keep()
    {
        var roles = new[] { At("Leeds"), At("York", title: "Java Developer"), At("Leeds", title: "Python Developer") };
        var query = new RoleQuery(Q: ".NET");

        var map = RoleMap.From(query.Apply(roles, PointOf).ToList(), PointOf);

        Assert.Equal([("Leeds", 1)], map.Places.Select(p => (p.Name, p.Roles.Count)));
    }
}
