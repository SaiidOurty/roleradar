namespace RoleRadar.Core;

/// <summary>
/// One advertiser lists a role in <see cref="ManyPlaces"/> or more places (#81): one advert copied into many towns,
/// common for training schemes and CV gathering. The role stays one role, says "Advertised in N places", is left out of
/// near-me results and loses <see cref="SignalScorer.ManyPlacesPenalty"/> points.
/// </summary>
/// <param name="Advertiser">The advertiser listing it most widely, as its adverts name it.</param>
/// <param name="Places">How many distinct located places that advertiser lists it in (<see cref="Count"/>).</param>
public sealed record PlaceSpread(string Advertiser, int Places)
{
    public const int ManyPlaces = 10;

    /// <summary>Places closer than this to one already counted are the same place: London, the City and Westminster.</summary>
    public const double SamePlaceKm = 10;

    private const double KmPerMile = 1.609344;

    /// <summary>
    /// Distinct located places among these names. Names are taken in a fixed (alphabetical) order, and a place counts only
    /// when it is more than <see cref="SamePlaceKm"/> from every place already counted, so towns a few km apart in a
    /// chain still count as several. Places without a location don't count.
    /// </summary>
    public static int Count(IEnumerable<string> places, Func<string, GeoPoint?> pointOf)
    {
        var counted = new List<GeoPoint>();
        foreach (var name in places.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (pointOf(name) is { } point && counted.All(c => GeoDistance.Miles(c, point) * KmPerMile > SamePlaceKm))
                counted.Add(point);
        }
        return counted.Count;
    }

    /// <summary>The advertiser listing the role in the most places, when that is <see cref="ManyPlaces"/> or more; else null.</summary>
    public static PlaceSpread? Of(RoleCluster role, Func<string, GeoPoint?> pointOf) =>
        role.Listings
            .Where(l => l.Company.Length > 0)
            .GroupBy(l => Text.PosterKey(l.Company))
            .Select(g => new PlaceSpread(g.First().Company, Count(g.Select(l => UkPlace.Name(l.Location)).OfType<string>(), pointOf)))
            .Where(s => s.Places >= ManyPlaces)
            .OrderByDescending(s => s.Places).ThenBy(s => s.Advertiser, StringComparer.Ordinal)
            .FirstOrDefault();
}
