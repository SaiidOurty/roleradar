namespace RoleRadar.Core;

/// <summary>
/// The outline of one UK region or nation (<see cref="UkRegions"/>): its polygons, each a list of rings whose first is
/// the outside and the rest are holes.
/// </summary>
public sealed record RegionShape(string Name, IReadOnlyList<IReadOnlyList<GeoPoint[]>> Polygons);
