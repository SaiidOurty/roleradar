using System.Text.Json;
using RoleRadar.Core;
using Microsoft.Extensions.Logging;

namespace RoleRadar.Infrastructure.Sources;

/// <summary>One page request shared by the job-board clients: send, check status, parse JSON.</summary>
internal static class JobBoardPage
{
    /// <summary>One page's listings, or why it failed; and the retries it took either way.</summary>
    public sealed record Result(IReadOnlyList<JobListing>? Listings, int Retries, string? Error);

    /// <summary>
    /// Fetches and parses one page. A failed call (an error status, no answer, a dropped connection, unreadable JSON)
    /// is logged and returned as an error; only the caller's own token cancelling throws.
    /// </summary>
    public static async Task<Result> FetchAsync(
        HttpClient http, HttpRequestMessage request, Func<JsonElement, IReadOnlyList<JobListing>> parse,
        ILogger log, string board, string keywords, CancellationToken ct)
    {
        using (request)
        {
            try
            {
                using var response = await http.SendAsync(request, ct);
                var retries = RetryHandler.RetriesOf(request);
                if (!response.IsSuccessStatusCode)
                {
                    log.LogWarning("{Board} returned {Status} for '{Keywords}' after {Retries} retries", board, (int)response.StatusCode, keywords, retries);
                    return new(null, retries, ((int)response.StatusCode).ToString());
                }
                using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                return new(parse(doc.RootElement), retries, null);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && Reason(ex) is { } reason)
            {
                var retries = RetryHandler.RetriesOf(request);
                log.LogWarning(ex, "{Board} request for '{Keywords}' failed ({Reason}) after {Retries} retries", board, keywords, reason, retries);
                return new(null, retries, reason);
            }
        }
    }

    /// <summary>
    /// A short, safe description of a failed call, for the run record: never the exception's message, which can carry
    /// an address (Adzuna's has its key in it). Null for an exception that is a bug rather than a failed call.
    /// </summary>
    public static string? Reason(Exception ex) => ex switch
    {
        TimeoutException or TaskCanceledException => "timed out",
        HttpRequestException => "connection failed",
        JsonException => "unreadable answer",
        _ => null,
    };
}
