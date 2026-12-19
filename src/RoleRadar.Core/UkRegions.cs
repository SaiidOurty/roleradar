namespace RoleRadar.Core;

/// <summary>
/// Puts a point in one of England's 9 regions or in Wales, Scotland or Northern Ireland, by the ONS outlines
/// (<see cref="RegionShape"/>), for pay by region (F5, #35). A point just outside every outline (the outlines are
/// simplified, so a harbour can fall in the sea) takes the nearest region within <see cref="MaxOffshoreKm"/>.
/// </summary>
public sealed class UkRegions
{
    /// <summary>The row fully remote roles get in place of a region.</summary>
    public const string Remote = "Remote";

    /// <summary>How far outside every outline a point may be and still take the nearest region.</summary>
    public const double MaxOffshoreKm = 10;

    private const double KmPerMile = 1.609344;

    private readonly IReadOnlyList<(string Name, GeoPoint[][] Rings, Box Box)> _polygons;

    public UkRegions(IEnumerable<RegionShape> shapes)
    {
        var list = shapes.ToList();
        Names = list.Select(s => s.Name).Distinct().ToList();
        _polygons = list.SelectMany(s => s.Polygons.Select(p => (s.Name, p.ToArray(), Box.Around(p[0])))).ToList();
    }

    /// <summary>Every region and nation in the outlines.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>The region or nation the point is in; null for a point outside the UK.</summary>
    public string? Of(GeoPoint point)
    {
        foreach (var (name, rings, box) in _polygons)
            if (box.Contains(point) && Inside(rings[0], point) && !rings.Skip(1).Any(hole => Inside(hole, point)))
                return name;

        var nearest = _polygons
            .Select(p => (p.Name, Km: p.Rings.SelectMany(r => r).Min(v => GeoDistance.Miles(point, v)) * KmPerMile))
            .MinBy(p => p.Km);
        return nearest.Km <= MaxOffshoreKm ? nearest.Name : null;
    }

    /// <summary>Whether the point is inside the ring, by counting how many edges a line due east of it crosses.</summary>
    private static bool Inside(GeoPoint[] ring, GeoPoint p)
    {
        var inside = false;
        for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
        {
            var (a, b) = (ring[i], ring[j]);
            if ((a.Latitude > p.Latitude) != (b.Latitude > p.Latitude)
                && p.Longitude < (b.Longitude - a.Longitude) * (p.Latitude - a.Latitude) / (b.Latitude - a.Latitude) + a.Longitude)
                inside = !inside;
        }
        return inside;
    }

    /// <summary>A polygon's bounding box, so most polygons are skipped without walking their edges.</summary>
    private readonly record struct Box(double South, double North, double West, double East)
    {
        public static Box Around(GeoPoint[] ring) =>
            new(ring.Min(v => v.Latitude), ring.Max(v => v.Latitude), ring.Min(v => v.Longitude), ring.Max(v => v.Longitude));

        public bool Contains(GeoPoint p) => p.Latitude >= South && p.Latitude <= North && p.Longitude >= West && p.Longitude <= East;
    }
}
