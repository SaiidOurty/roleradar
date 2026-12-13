namespace RoleRadar.Core;

/// <summary>A point on the map, in degrees (WGS84, as postcodes.io and the ONS give them).</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude);

public static class GeoDistance
{
    private const double EarthRadiusMiles = 3958.8;

    /// <summary>Straight-line (great-circle) distance in miles, by the haversine formula. Roads are longer.</summary>
    public static double Miles(GeoPoint a, GeoPoint b)
    {
        static double Radians(double degrees) => degrees * Math.PI / 180;
        var dLat = Radians(b.Latitude - a.Latitude);
        var dLon = Radians(b.Longitude - a.Longitude);
        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(Radians(a.Latitude)) * Math.Cos(Radians(b.Latitude)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusMiles * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }
}
