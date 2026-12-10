using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using RoleRadar.Core;
using Microsoft.Extensions.Logging;

namespace RoleRadar.Infrastructure.Sources;

/// <summary>
/// Turns postcodes into town names ("M16 0TT" -> "Trafford") with the free, open
/// postcodes.io API (Open Government Licence data). Results are cached for the
/// life of the process; lookups that fail leave the postcode as it was.
/// </summary>
public sealed class PostcodeTowns(HttpClient http, PostcodeCache cache, ILogger<PostcodeTowns> log)
{
    private const int BatchSize = 100; // postcodes.io bulk limit

    /// <summary>Replaces postcode locations with their town, in place.</summary>
    public async Task ResolveAsync(IReadOnlyCollection<JobListing> listings, CancellationToken ct = default)
    {
        var wanted = listings
            .Select(l => UkPostcode.TryNormalise(l.Location, out var pc) ? pc : null)
            .OfType<string>().Distinct()
            .Where(pc => !cache.Towns.ContainsKey(pc))
            .ToList();

        foreach (var batch in wanted.Chunk(BatchSize))
        {
            try
            {
                using var response = await http.PostAsJsonAsync("https://api.postcodes.io/postcodes", new { postcodes = batch }, ct);
                response.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
                foreach (var (postcode, town) in Parse(doc.RootElement)) cache.Towns[postcode] = town;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                log.LogWarning(ex, "Postcode lookup failed for {Count} postcodes; keeping them as-is", batch.Length);
            }
        }

        // Retired or unknown full postcodes: fall back to the district (outcode), e.g. "MK9" -> "Milton Keynes".
        foreach (var group in wanted.Where(pc => !cache.Towns.ContainsKey(pc)).GroupBy(pc => pc.Split(' ')[0]))
        {
            try
            {
                using var doc = JsonDocument.Parse(await http.GetStreamAsync($"https://api.postcodes.io/outcodes/{Uri.EscapeDataString(group.Key)}", ct));
                if (ParseOutcode(doc.RootElement) is { } town)
                    foreach (var pc in group) cache.Towns[pc] = town;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                log.LogDebug(ex, "Outcode lookup failed for {Outcode}", group.Key);
            }
        }

        foreach (var l in listings)
        {
            if (UkPostcode.TryNormalise(l.Location, out var pc) && cache.Towns.TryGetValue(pc, out var town))
                l.Location = town;
        }
    }

    /// <summary>Reads a postcodes.io outcode response: the first district it covers.</summary>
    internal static string? ParseOutcode(JsonElement root) =>
        root.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.Object &&
        r.TryGetProperty("admin_district", out var d) && d.ValueKind == JsonValueKind.Array && d.GetArrayLength() > 0
            ? Tidy(d[0].GetString() ?? "") is { Length: > 0 } t ? t : null
            : null;

    /// <summary>"Kingston upon Hull, City of" -> "Kingston upon Hull".</summary>
    internal static string Tidy(string town)
    {
        foreach (var suffix in new[] { ", City of", ", County of" })
            if (town.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return town[..^suffix.Length];
        return town;
    }

    /// <summary>Reads a postcodes.io bulk response into (normalised postcode, town) pairs.</summary>
    internal static IEnumerable<(string Postcode, string Town)> Parse(JsonElement root)
    {
        if (!root.TryGetProperty("result", out var results) || results.ValueKind != JsonValueKind.Array) yield break;
        foreach (var item in results.EnumerateArray())
        {
            if (!item.TryGetProperty("result", out var r) || r.ValueKind != JsonValueKind.Object) continue;
            var postcode = r.Str("postcode");
            var town = r.Str("admin_district") ?? r.Str("parish") ?? r.Str("region");
            if (postcode is not null && !string.IsNullOrWhiteSpace(town) && UkPostcode.TryNormalise(postcode, out var pc))
                yield return (pc, Tidy(town));
        }
    }
}

/// <summary>Process-wide cache so each postcode is looked up once.</summary>
public sealed class PostcodeCache
{
    public ConcurrentDictionary<string, string> Towns { get; } = new(StringComparer.OrdinalIgnoreCase);
}
