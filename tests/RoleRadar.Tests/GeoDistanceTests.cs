using RoleRadar.Core;

namespace RoleRadar.Tests;

public sealed class GeoDistanceTests
{
    private static readonly GeoPoint London = new(51.5074, -0.1278);
    private static readonly GeoPoint Manchester = new(53.4808, -2.2426);
    private static readonly GeoPoint Cambridge = new(52.2053, 0.1218);
    private static readonly GeoPoint Oxford = new(51.7520, -1.2577);

    [Fact]
    public void Distances_between_known_cities_are_right_to_within_a_mile()
    {
        Assert.Equal(163, GeoDistance.Miles(London, Manchester), 0);   // great-circle distance, not by road
        Assert.Equal(67, GeoDistance.Miles(Cambridge, Oxford), 0);
    }

    [Fact]
    public void A_place_is_no_distance_from_itself_and_distance_is_the_same_both_ways()
    {
        Assert.Equal(0, GeoDistance.Miles(Cambridge, Cambridge), 6);
        Assert.Equal(GeoDistance.Miles(London, Oxford), GeoDistance.Miles(Oxford, London), 9);
    }
}
