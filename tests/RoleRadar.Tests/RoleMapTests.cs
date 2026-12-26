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
        ["Peterborough"] = new(52.573, -0.241),
        ["Cambridge"] = new(52.205, 0.119),
        ["Manchester"] = new(53.48, -2.243),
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
    public void In_a_near_search_a_role_is_drawn_once_at_its_nearest_place_inside_the_radius()
    {
        // Round 3, PR 11: .NET near Peterborough within 50 miles drew a pin at Manchester, about 100 miles off.
        var role = Role(Cluster(Listing(location: "Manchester"), Listing(company: "Bluefin Recruitment", location: "Cambridge"),
            Listing(company: "Noir", location: "Peterborough")));

        var map = RoleMap.From([role], PointOf, (Towns["Peterborough"], 50));

        var place = Assert.Single(map.Places);
        Assert.Equal("Peterborough", place.Name);
        Assert.Equal(1, map.RolesShown);
    }

    [Fact]
    public void Places_outside_the_radius_are_left_off_the_map()
    {
        var role = Role(Cluster(Listing(location: "Manchester"), Listing(company: "Bluefin Recruitment", location: "Cambridge")));

        Assert.Equal(["Cambridge"], RoleMap.From([role], PointOf, (Towns["Peterborough"], 50)).Places.Select(p => p.Name));
        Assert.Equal(["Cambridge", "Manchester"], RoleMap.From([role], PointOf).Places.Select(p => p.Name).Order());   // no near search: every place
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
