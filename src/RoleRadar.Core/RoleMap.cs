using System.Globalization;

namespace RoleRadar.Core;

/// <summary>
/// The roles map (#88), built from roles the page has already filtered (<see cref="RoleQuery.Apply"/>), so the map
/// and the list always agree. One <see cref="MapPlace"/> per located point; a role in several places appears at each.
/// Remote roles, roles with no located place and roles one advertiser lists in many places (<see cref="RoleView.Spread"/>)
/// stay off the map and are counted in <see cref="LeftOut"/>. In a "near" search a role appears once, at its nearest
/// place inside the radius (round 3, PR 11: a Peterborough search drew a role at Manchester, 100 miles off).
/// </summary>
public sealed record RoleMap(IReadOnlyList<MapPlace> Places, MapLeftOut LeftOut)
{
    /// <summary>How many distinct roles are on the map (a role in several places counts once).</summary>
    public int RolesShown { get; init; }

    /// <param name="near">The searched place and radius in miles; null with no "near" search.</param>
    public static RoleMap From(IReadOnlyList<RoleView> roles, Func<string, GeoPoint?> pointOf, (GeoPoint From, double Miles)? near = null)
    {
        int remote = 0, unlocated = 0, manyPlaces = 0;
        var shown = new List<(RoleView Role, string Name, GeoPoint Point)>();
        var rolesShown = 0;
        foreach (var role in roles)
        {
            if (role.Spread is not null) { manyPlaces++; continue; }
            if (RoleQuery.IsRemote(role)) { remote++; continue; }
            var located = role.Cluster.Locations
                .Select(name => (Name: name, Point: pointOf(name)))
                .Where(x => x.Point is not null)
                .DistinctBy(x => x.Point)
                .ToList();
            if (near is { } n)
                located = located.Select(x => (x.Name, x.Point, Miles: GeoDistance.Miles(n.From, x.Point!.Value)))
                    .Where(x => x.Miles <= n.Miles).OrderBy(x => x.Miles).Take(1)
                    .Select(x => (x.Name, x.Point)).ToList();
            if (located.Count == 0) { unlocated++; continue; }
            rolesShown++;
            shown.AddRange(located.Select(x => (role, x.Name, x.Point!.Value)));
        }

        var places = shown
            .GroupBy(x => x.Point)
            .Select(g => new MapPlace(KeyOf(g.Key),
                g.GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(n => n.Count()).ThenBy(n => n.Key, StringComparer.OrdinalIgnoreCase).First().Key,
                g.Key,
                g.Select(x => x.Role).ToList()))
            .OrderByDescending(p => p.Roles.Count).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new RoleMap(places, new MapLeftOut(remote, unlocated, manyPlaces)) { RolesShown = rolesShown };
    }

    /// <summary>The place with this <see cref="MapPlace.Key"/>, or null (a stale key from an earlier filter).</summary>
    public MapPlace? Find(string key) => Places.FirstOrDefault(p => p.Key == key);

    private static string KeyOf(GeoPoint point) =>
        string.Create(CultureInfo.InvariantCulture, $"{point.Latitude:F4},{point.Longitude:F4}");
}
