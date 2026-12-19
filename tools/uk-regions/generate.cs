// Builds src/RoleRadar.Infrastructure/Places/Data/uk-regions.geojson: the outlines of England's 9 regions and of
// Wales, Scotland and Northern Ireland, so a located place can be put in its region for pay by region (F5, #35).
//
// Usage (from the repo root):
//   dotnet run tools/uk-regions/generate.cs > src/RoleRadar.Infrastructure/Places/Data/uk-regions.geojson
//
// Source: Office for National Statistics, Open Geography Portal, "Regions (December 2024) Boundaries EN BUC" and
// "Countries (December 2024) Boundaries UK BUC" (ultra generalised, clipped to the coastline), read as GeoJSON in WGS84
// with 4 decimal places (about 10 m). Open Government Licence v3.0. England's outline is left out: its regions cover it.
//
// Last run: 2026-12-19.

using System.Text.Json;
using System.Text.Json.Nodes;

const string Service = "https://services1.arcgis.com/ESMARspQHYMw9BZ9/arcgis/rest/services";
using var http = new HttpClient();

async Task<IEnumerable<JsonObject>> Layer(string name, string codeField, string nameField)
{
    var url = $"{Service}/{name}/FeatureServer/0/query?where=1%3D1&outFields={codeField},{nameField}&outSR=4326&geometryPrecision=4&f=geojson";
    var json = JsonNode.Parse(await http.GetStringAsync(url))!;
    return json["features"]!.AsArray().Select(f => new JsonObject
    {
        ["type"] = "Feature",
        ["properties"] = new JsonObject { ["code"] = f!["properties"]![codeField]!.GetValue<string>(), ["name"] = f["properties"]![nameField]!.GetValue<string>() },
        ["geometry"] = f["geometry"]!.DeepClone(),
    });
}

var regions = await Layer("Regions_December_2024_Boundaries_EN_BUC", "RGN24CD", "RGN24NM");
var nations = (await Layer("Countries_December_2024_Boundaries_UK_BUC", "CTRY24CD", "CTRY24NM"))
    .Where(f => !f["properties"]!["code"]!.GetValue<string>().StartsWith('E'));
var features = regions.Concat(nations).OrderBy(f => f["properties"]!["code"]!.GetValue<string>(), StringComparer.Ordinal).ToList();
if (features.Count != 12) throw new InvalidOperationException($"Expected 12 regions and nations, got {features.Count}.");

var output = new JsonObject
{
    ["type"] = "FeatureCollection",
    ["source"] = "Office for National Statistics: Regions (December 2024) Boundaries EN BUC and Countries (December 2024) Boundaries UK BUC, read 2026-12-19 by tools/uk-regions/generate.cs.",
    ["licence"] = "Contains public sector information licensed under the Open Government Licence v3.0. Source: Office for National Statistics. Contains OS data (c) Crown copyright and database right 2024.",
    ["features"] = new JsonArray(features.ToArray<JsonNode>()),
};
Console.Out.Write(output.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
Console.Out.Write('\n');
return 0;
