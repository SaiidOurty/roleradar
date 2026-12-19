using System.Text.Json;
using RoleRadar.Core;

namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// Reads the ONS region and nation outlines shipped with the app (Places/Data/uk-regions.geojson, built by
/// tools/uk-regions/generate.cs). The file has its own version: changing it doesn't re-check stored place results.
/// </summary>
public static class UkRegionsData
{
    private const string File = "uk-regions.geojson";

    public static UkRegions Load() => Parse(PlaceReferenceData.Resource(File));

    public static UkRegions Parse(string geoJson)
    {
        using var doc = JsonDocument.Parse(geoJson);
        return new(doc.RootElement.GetProperty("features").EnumerateArray().Select(Shape).ToList());
    }

    private static RegionShape Shape(JsonElement feature)
    {
        var geometry = feature.GetProperty("geometry");
        var coordinates = geometry.GetProperty("coordinates");
        var polygons = geometry.GetProperty("type").GetString() switch
        {
            "Polygon" => [Polygon(coordinates)],
            "MultiPolygon" => coordinates.EnumerateArray().Select(Polygon).ToList(),
            var other => throw new InvalidDataException($"{File}: unexpected geometry {other}."),
        };
        return new(feature.GetProperty("properties").GetProperty("name").GetString()!, polygons);
    }

    // GeoJSON positions are [longitude, latitude].
    private static IReadOnlyList<GeoPoint[]> Polygon(JsonElement rings) =>
        rings.EnumerateArray().Select(r => r.EnumerateArray().Select(v => new GeoPoint(v[1].GetDouble(), v[0].GetDouble())).ToArray()).ToList();
}
