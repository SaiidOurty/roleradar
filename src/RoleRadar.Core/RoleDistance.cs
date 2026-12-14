namespace RoleRadar.Core;

/// <summary>
/// How far a role is from a visitor: a straight line to the nearest of its places that has a location, never a
/// commute or the workplace itself (a place is its town's centre; London is the City of London's).
/// </summary>
/// <param name="Place">The role's place measured to, as its adverts name it.</param>
public sealed record RoleDistance(string Place, double Miles)
{
    /// <summary>"about 12 miles", "about 1 mile" or "under 1 mile": rounded, because the places are town centres.</summary>
    public string Text => Miles < 1 ? "under 1 mile" : RoundedMiles == 1 ? "about 1 mile" : $"about {RoundedMiles} miles";

    public int RoundedMiles => (int)Math.Round(Miles, MidpointRounding.AwayFromZero);

    /// <summary>The nearest of the role's located places to <paramref name="from"/>; null when none has a location.</summary>
    public static RoleDistance? Nearest(RoleCluster cluster, GeoPoint from, Func<string, GeoPoint?> pointOf) =>
        cluster.Locations
            .Select(place => pointOf(place) is { } point ? new RoleDistance(place, GeoDistance.Miles(from, point)) : null)
            .OfType<RoleDistance>()
            .MinBy(d => d.Miles);
}
