using System.Text.Json;
using RoleRadar.Core;
using Microsoft.Extensions.Logging;

namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// Searches place names in Ordnance Survey's Open Names through the free postcodes.io API (Open Government Licence):
/// "Farnham" gives the town in Surrey and the villages in Dorset, Suffolk and North Yorkshire, each with its district,
/// county and coordinates.
/// </summary>
public sealed class PlaceSearchClient(HttpClient http, ILogger<PlaceSearchClient> log)
{
    private static readonly Uri BaseAddress = new("https://api.postcodes.io/");

    /// <summary>A short pause before each call, so a first run's few hundred searches stay well within fair use.</summary>
    internal TimeSpan PauseBetweenCalls { get; init; } = TimeSpan.FromMilliseconds(100);

    /// <summary>The places of that name or starting with it; null if the search couldn't be made (try again later).</summary>
    public async Task<IReadOnlyList<PlaceCandidate>?> SearchAsync(string name, CancellationToken ct)
    {
        await Task.Delay(PauseBetweenCalls, ct);
        try
        {
            using var response = await http.GetAsync(new Uri(BaseAddress, $"places?limit=100&q={Uri.EscapeDataString(name)}"), ct);
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("Place search returned {Status}", (int)response.StatusCode);
                return null;
            }
            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return Parse(doc.RootElement);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning("Place search failed: {Message}", ex.Message);
            return null;
        }
    }

    /// <summary>Reads a postcodes.io /places answer; no matches comes back as a null result, which is an empty list.</summary>
    public static IReadOnlyList<PlaceCandidate> Parse(JsonElement root)
    {
        if (!root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Array) return [];
        var found = new List<PlaceCandidate>();
        foreach (var place in result.EnumerateArray())
        {
            if (Str(place, "name_1") is not { } name || Str(place, "local_type") is not { } type) continue;
            if (!place.TryGetProperty("latitude", out var lat) || lat.ValueKind != JsonValueKind.Number) continue;
            if (!place.TryGetProperty("longitude", out var lon) || lon.ValueKind != JsonValueKind.Number) continue;
            found.Add(new PlaceCandidate(name, Str(place, "name_2"), type, Str(place, "district_borough"),
                Str(place, "county_unitary"), new GeoPoint(lat.GetDouble(), lon.GetDouble()), Str(place, "country")));
        }
        return found;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
}
