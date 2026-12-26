namespace RoleRadar.Infrastructure.Sources;

/// <summary>
/// Asks reed.co.uk whether an advert's page is still there: one HEAD request, no page downloaded or read. Only Reed's own
/// job pages are asked, never another site an advert links to.
/// </summary>
public sealed class AdvertPageChecker(HttpClient http)
{
    /// <summary>Time between checks, so the checks stay a light, steady trickle.</summary>
    internal TimeSpan PauseBetweenCalls { get; init; } = TimeSpan.FromMilliseconds(750);

    /// <summary>The page's HTTP status; null when it isn't a reed.co.uk job page or there was no answer.</summary>
    public async Task<int?> StatusAsync(string url, CancellationToken ct)
    {
        if (!IsReedJobPage(url)) return null;
        await Task.Delay(PauseBetweenCalls, ct);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            return (int)response.StatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>An https page under reed.co.uk/jobs/.</summary>
    public static bool IsReedJobPage(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && (u.Host == "www.reed.co.uk" || u.Host == "reed.co.uk") && u.AbsolutePath.StartsWith("/jobs/", StringComparison.Ordinal);
}
