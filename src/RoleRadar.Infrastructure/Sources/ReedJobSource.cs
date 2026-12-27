using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using RoleRadar.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Sources;

public sealed class ReedOptions
{
    public string? ApiKey { get; set; }
    public int MaxResultsPerQuery { get; set; } = 200;

    /// <summary>Most details calls per poll: one per new advert, so the first polls work through the backlog.</summary>
    public int MaxDetailsPerRun { get; set; } = 300;

    /// <summary>Live adverts are read again after this many days, to keep their applications count current.</summary>
    public int RefreshDetailsAfterDays { get; set; } = 7;

    /// <summary>
    /// Share of <see cref="MaxDetailsPerRun"/> kept for live adverts never read in full, so re-reads of week-old or quiet
    /// adverts can't starve them (round 3, PR 01). Re-reads still get the slots unread adverts don't need.
    /// </summary>
    public int UnreadSharePercent { get; set; } = 70;

    /// <summary>
    /// Extra reads per poll for unread live adverts while there's a backlog: works through it in a few polls at the
    /// usual pace (one call every quarter second) instead of starving at <see cref="MaxDetailsPerRun"/>. 0 switches it off.
    /// </summary>
    public int MaxBackfillPerRun { get; set; } = 1200;

    /// <summary>
    /// After a failed details call (a rate limit, say), wait this long and try the same advert again, doubling each time,
    /// or as long as Reed's Retry-After asks (up to two minutes). Four failures in a row end the run; the rest wait for
    /// the next poll.
    /// </summary>
    public int DetailsRetryPauseSeconds { get; set; } = 15;

    /// <summary>
    /// An advert missing from Reed's searches for this many hours has "gone quiet": its details are read again, ahead of
    /// the weekly refresh, to see whether Reed has closed it (#165). Searches run every few hours, so a day is well past
    /// one missed run.
    /// </summary>
    public int RecheckQuietAfterHours { get; set; } = 24;

    /// <summary>
    /// Most advert pages checked per poll (fix prompt round 2, PR 4): one light HEAD request each to the advert's page on
    /// reed.co.uk, which answers 404 once Reed has taken the advert down, even while its search still returns it. 0
    /// switches the checks off. At one check every 1-2 seconds (round 3, PR 02), 700 takes about 17 minutes, and four polls
    /// a day cover about 2,800 live adverts.
    /// </summary>
    public int MaxPageChecksPerRun { get; set; } = 700;

    /// <summary>A live advert's page is checked again once this many hours have passed: daily, with room for the poll times.</summary>
    public int RecheckPagesAfterHours { get; set; } = 20;
}

/// <summary>
/// Reed.co.uk Jobseeker API (https://www.reed.co.uk/developers/jobseeker).
/// Basic auth with the API key as the username. Reed exposes agency/direct as
/// search filters, so each query runs once per poster type to tag listings.
/// </summary>
public sealed class ReedJobSource(HttpClient http, IOptions<ReedOptions> options, ILogger<ReedJobSource> log) : IJobSource
{
    private const int PageSize = 100;
    private static readonly TimeSpan PauseBetweenCalls = TimeSpan.FromMilliseconds(250);
    public JobSource Source => JobSource.Reed;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.ApiKey);

    public async Task<SearchResult> SearchAsync(string keywords, string? location, CancellationToken ct)
    {
        if (!IsConfigured) return SearchResult.Empty;
        var results = new Dictionary<string, JobListing>();
        var retries = 0;
        string? error = null;

        foreach (var (filter, poster) in new[]
                 {
                     ("postedByRecruitmentAgency", PosterType.Agency),
                     ("postedByDirectEmployer", PosterType.DirectEmployer),
                 })
        {
            for (var skip = 0; skip < options.Value.MaxResultsPerQuery; skip += PageSize)
            {
                var url = $"https://www.reed.co.uk/api/1.0/search?keywords={Uri.EscapeDataString(keywords)}" +
                          (string.IsNullOrWhiteSpace(location) ? "" : $"&locationName={Uri.EscapeDataString(location)}") +
                          $"&{filter}=true&resultsToTake={PageSize}&resultsToSkip={skip}";
                // A poll runs ~45 searches, each paged twice over: space the calls out rather than burst them.
                await Task.Delay(PauseBetweenCalls, ct);
                var page = await JobBoardPage.FetchAsync(http, Request(url), root => Parse(root, poster), log, "Reed", keywords, ct);
                retries += page.Retries;
                // A failed page ends this filter's paging; the pages before it are kept and the other filter still runs.
                if (page.Listings is null)
                {
                    error ??= page.Error;
                    break;
                }
                foreach (var l in page.Listings) results.TryAdd(l.ExternalId, l);
                if (page.Listings.Count < PageSize) break;
            }
        }
        return new(results.Values.ToList(), retries, error);
    }

    /// <summary>
    /// One advert's details (https://www.reed.co.uk/api/1.0/jobs/{id}). Returns the board's answer, an empty result
    /// for a job it no longer has, or a failed result (logged) when the call should be tried again later: a refusal, a rate
    /// limit (with the wait Reed asked for, if any), a timeout or a dropped connection. It never throws for those, so one
    /// bad call can't end a run and lose its unsaved reads (round 3, PR 01).
    /// </summary>
    public async Task<DetailsResult> DetailsAsync(string jobId, CancellationToken ct)
    {
        if (!IsConfigured) return DetailsResult.Failure("Reed isn't configured");
        await Task.Delay(PauseBetweenCalls, ct);
        using var request = Request($"https://www.reed.co.uk/api/1.0/jobs/{Uri.EscapeDataString(jobId)}");
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning("Reed details for job {JobId} failed: {Error}", jobId, ex.GetType().Name);
            return DetailsResult.Failure("no answer from Reed");
        }
        using var _ = response;
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return new(null, []);
        if (!response.IsSuccessStatusCode)
        {
            log.LogWarning("Reed returned {Status} for the details of job {JobId}", (int)response.StatusCode, jobId);
            return DetailsResult.Failure($"Reed answered {(int)response.StatusCode}", response.Headers.RetryAfter?.Delta);
        }
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var root = doc.RootElement;
        var fields = root.ValueKind == JsonValueKind.Object ? root.EnumerateObject().Select(p => p.Name).ToList() : [];
        return new(ParseDetails(root), fields);
    }

    /// <summary>
    /// A details answer, with the field names it carried so the log can show what Reed actually returns. A failed call has
    /// <see cref="Failed"/> set, a reason in plain words, and the wait Reed asked for when it said.
    /// </summary>
    public sealed record DetailsResult(AdvertDetails? Details, IReadOnlyList<string> Fields, string? Failed = null, TimeSpan? RetryAfter = null)
    {
        public static DetailsResult Failure(string reason, TimeSpan? retryAfter = null) => new(null, [], reason, retryAfter);
    }

    /// <summary>Reed answers an unknown id with a blank job, so no title and no text means nothing to record.</summary>
    public static AdvertDetails? ParseDetails(JsonElement j)
    {
        if (j.ValueKind != JsonValueKind.Object) return null;
        var text = SourceText.Plain(j.Str("jobDescription"));
        if (text.Length == 0 && string.IsNullOrWhiteSpace(j.Str("jobTitle"))) return null;
        return new AdvertDetails(
            SalaryType: Label(j.Str("salaryType")),
            ContractType: Label(j.Str("contractType")),
            ExpiresAt: j.UkDate("expirationDate"),
            ApplyUrl: SourceText.SafeUrl(j.Str("externalUrl")) is { Length: > 0 } url ? url : null,
            FullText: text,
            // Reed's public API answered 0 for every advert read in production, old and new, so 0 means "not shared"
            // rather than "nobody has applied": only a positive count is kept.
            Applications: j.Int("applicationCount") is > 0 and var applications ? applications : null,
            Lines: SourceText.Lines(j.Str("jobDescription")));
    }

    private static string? Label(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

    private HttpRequestMessage Request(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes($"{options.Value.ApiKey}:")));
        return request;
    }

    public static IReadOnlyList<JobListing> Parse(JsonElement root, PosterType poster)
    {
        if (!root.TryGetProperty("results", out var items) || items.ValueKind != JsonValueKind.Array) return [];
        return items.EnumerateArray().Select(j => new JobListing
        {
            Source = JobSource.Reed,
            ExternalId = j.GetProperty("jobId").GetRawText().Trim('"'),
            Title = SourceText.Clean(j.Str("jobTitle")),
            Company = j.Str("employerName") ?? "",
            PosterType = poster,
            Location = j.Str("locationName") ?? "",
            SalaryMin = j.Dec("minimumSalary"),
            SalaryMax = j.Dec("maximumSalary"),
            Description = SourceText.Clean(j.Str("jobDescription")),
            Url = SourceText.SafeUrl(j.Str("jobUrl")),
            PostedAt = j.UkDate("date"),
            ExpiresAt = j.UkDate("expirationDate"),
        }).ToList();
    }
}
