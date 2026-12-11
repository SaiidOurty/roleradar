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

    public async Task<IReadOnlyList<JobListing>> SearchAsync(string keywords, string? location, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var auth = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{options.Value.ApiKey}:"));
        var results = new Dictionary<string, JobListing>();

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
                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", auth);
                var page = await JobBoardPage.FetchAsync(http, request, root => Parse(root, poster), log, "Reed", keywords, ct);
                if (page is null) break;
                foreach (var l in page) results.TryAdd(l.ExternalId, l);
                if (page.Count < PageSize) break;
            }
        }
        return results.Values.ToList();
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
