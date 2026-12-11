using System.Text.Json;
using RoleRadar.Core;
using Microsoft.Extensions.Logging;

namespace RoleRadar.Infrastructure.Sources;

/// <summary>One page request shared by the job-board clients: send, check status, parse JSON.</summary>
internal static class JobBoardPage
{
    /// <summary>Returns the parsed listings, or null when the board answered with an error (logged).</summary>
    public static async Task<IReadOnlyList<JobListing>?> FetchAsync(
        HttpClient http, HttpRequestMessage request, Func<JsonElement, IReadOnlyList<JobListing>> parse,
        ILogger log, string board, string keywords, CancellationToken ct)
    {
        using (request)
        {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("{Board} returned {Status} for '{Keywords}'", board, (int)response.StatusCode, keywords);
                return null;
            }
            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return parse(doc.RootElement);
        }
    }
}
