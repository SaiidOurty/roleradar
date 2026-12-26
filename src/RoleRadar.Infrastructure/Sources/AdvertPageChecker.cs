namespace RoleRadar.Infrastructure.Sources;

/// <summary>
/// Asks reed.co.uk whether an advert's page is still there: one HEAD request, no page downloaded or read. Only Reed's own
/// job pages are asked, never another site an advert links to. Checks are paced at one every one to two seconds, with
/// random jitter, as an ordinary visitor might; nothing tries to get round Reed's bot protection: a refusal is reported,
/// and the caller waits (round 3, PR 02).
/// </summary>
public sealed class AdvertPageChecker(HttpClient http)
{
    /// <summary>The shortest time between checks; each wait adds up to as much again at random.</summary>
    internal TimeSpan PauseBetweenCalls { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>The page's HTTP status (null when it isn't a reed.co.uk job page or there was no answer), and any Retry-After.</summary>
    public sealed record Answer(int? Status, TimeSpan? RetryAfter = null);

    /// <summary>Checks one page.</summary>
    public async Task<Answer> CheckAsync(string url, CancellationToken ct)
    {
        if (!IsReedJobPage(url)) return new(null);
        await Task.Delay(PauseBetweenCalls * (1 + Random.Shared.NextDouble()), ct);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var retryAfter = response.Headers.RetryAfter switch
            {
                { Delta: { } delta } => delta,
                { Date: { } date } when date > DateTimeOffset.UtcNow => date - DateTimeOffset.UtcNow,
                _ => (TimeSpan?)null,
            };
            return new((int)response.StatusCode, retryAfter);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new(null);
        }
    }

    /// <summary>An https page under reed.co.uk/jobs/.</summary>
    public static bool IsReedJobPage(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && (u.Host == "www.reed.co.uk" || u.Host == "reed.co.uk") && u.AbsolutePath.StartsWith("/jobs/", StringComparison.Ordinal);
}
