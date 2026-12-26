using RoleRadar.Core;
using RoleRadar.Web.Api.Contracts;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// Fix prompt round 2, PR 9: /api/roles lists at most five of a role's places, with locationCount saying how many it has
/// (one live role was listed under 117); /api/roles/{id} keeps them all. Distances and near searches still use every place.
/// </summary>
public class ApiLocationsTests
{
    // Eight towns, listed in this order; only York is near the visitor.
    private static readonly (string Name, GeoPoint Point)[] Towns =
    [
        ("Bristol", new(51.4545, -2.5879)), ("Cardiff", new(51.4816, -3.1791)), ("Exeter", new(50.7184, -3.5339)),
        ("Plymouth", new(50.3755, -4.1427)), ("Swindon", new(51.5558, -1.7797)), ("Bath", new(51.3811, -2.3590)),
        ("York", new(53.9590, -1.0815)), ("Truro", new(50.2632, -5.0510)),
    ];

    private static RoleView Spread() =>
        Role(Towns.Select(t => Listing(title: "Junior Developer", company: "Fabrikam Systems", poster: PosterType.DirectEmployer, location: t.Name)).ToArray());

    private static GeoPoint? PointOf(string place) => Towns.FirstOrDefault(t => t.Name == place) is { Name: not null } t ? t.Point : null;

    [Fact]
    public void The_list_shows_five_places_and_how_many_there_are()
    {
        var role = Spread();
        Assert.Equal(8, role.Cluster.Locations.Count);   // one role, eight places

        var summary = RoleSummary.From(role, maxLocations: RoleSummary.ListLocations);

        Assert.Equal(role.Cluster.Locations.Take(5), summary.Locations);
        Assert.Equal(8, summary.LocationCount);
    }

    [Fact]
    public void A_single_role_lists_every_place()
    {
        var role = Spread();

        var detail = RoleDetail.From(role, Now);

        Assert.Equal(role.Cluster.Locations, detail.Role.Locations);
        Assert.Equal(8, detail.Role.LocationCount);
    }

    [Fact]
    public void A_role_with_few_places_is_unchanged()
    {
        var summary = RoleSummary.From(Role(Listing(location: "Leeds")), maxLocations: RoleSummary.ListLocations);

        Assert.Equal(["Leeds"], summary.Locations);
        Assert.Equal(1, summary.LocationCount);
    }

    [Fact]
    public void Near_me_still_finds_a_role_by_a_place_cut_from_the_list()
    {
        var role = Spread();
        var near = new VisitorLocation("YO1", new GeoPoint(53.9600, -1.0873), IsPostcodeDistrict: true);
        var query = new RoleQuery(Near: near, Radius: 10);

        var found = query.Apply([role], PointOf).ToList();
        var summary = RoleSummary.From(found.Single(), DistanceDto.From(query.DistanceTo(role, PointOf), near), RoleSummary.ListLocations);

        Assert.DoesNotContain("York", summary.Locations);   // not among the five listed...
        Assert.Equal("York", summary.Distance!.Place);     // ...but the distance is to York all the same
    }
}
