using System.Net;
using System.Text.Json;
using RoleRadar.Core;
using Microsoft.Extensions.Logging;

namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// Finds a postcode district's centre with postcodes.io (<c>/outcodes/BT1</c>), for Northern Ireland only: Great Britain's
/// districts are answered from <see cref="PostcodeDistricts"/>. Only the district is ever sent, never a full postcode.
/// </summary>
public sealed class PostcodeDistrictClient(HttpClient http, ILogger<PostcodeDistrictClient> log)
{
    private static readonly Uri BaseAddress = new("https://api.postcodes.io/");

    /// <summary>The district's centre; a null centre means there's no such district; not answered means try again later.</summary>
    public async Task<(bool Answered, GeoPoint? Centre)> CentreOfAsync(string district, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(new Uri(BaseAddress, $"outcodes/{Uri.EscapeDataString(district)}"), ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return (true, null);
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("Postcode district lookup returned {Status}", (int)response.StatusCode);
                return (false, null);
            }
            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return (true, Parse(doc.RootElement));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning("Postcode district lookup failed: {Message}", ex.Message);
            return (false, null);
        }
    }

    /// <summary>Reads a postcodes.io /outcodes answer: its centre, or null when it has none.</summary>
    public static GeoPoint? Parse(JsonElement root) =>
        root.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Object
        && result.TryGetProperty("latitude", out var lat) && lat.ValueKind == JsonValueKind.Number
        && result.TryGetProperty("longitude", out var lon) && lon.ValueKind == JsonValueKind.Number
            ? new GeoPoint(lat.GetDouble(), lon.GetDouble())
            : null;
}
