namespace RoleRadar.Core;

/// <summary>
/// One marker on the roles map (#88): a located place and the roles there, in the list's order. Every role is shown at
/// its town's centre, so a place is approximate.
/// </summary>
/// <param name="Key">Identifies the place between the page and the map (its point, to 4 decimal places).</param>
/// <param name="Name">The place name most of its roles use.</param>
public sealed record MapPlace(string Key, string Name, GeoPoint Point, IReadOnlyList<RoleView> Roles);

/// <summary>Roles the map can't place, by reason; the list still shows them.</summary>
public sealed record MapLeftOut(int Remote, int Unlocated, int ManyPlaces)
{
    public int Total => Remote + Unlocated + ManyPlaces;
}
