using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RoleRadar.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Sources;

public interface IJobSource
{
    JobSource Source { get; }
    bool IsConfigured { get; }
    Task<IReadOnlyList<JobListing>> SearchAsync(string keywords, string? location, CancellationToken ct);
}

public sealed class ReedOptions
{
    public string? ApiKey { get; set; }
    public int MaxResultsPerQuery { get; set; } = 200;
}

public sealed class AdzunaOptions
{
    public string? AppId { get; set; }
    public string? AppKey { get; set; }
    public int MaxPagesPerQuery { get; set; } = 4;
}

internal static partial class SourceText
{
    public const int SnippetLength = 500;

    public static string Clean(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var text = WebUtility.HtmlDecode(Tags().Replace(html, " "));
        text = Spaces().Replace(text, " ").Trim();
        return text.Length <= SnippetLength ? text : text[..SnippetLength].TrimEnd() + "…";
    }

    /// <summary>Only absolute http(s) links from a job board are kept; anything else (javascript:, data:, relative) is dropped.</summary>
    public static string SafeUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)
            ? u.AbsoluteUri
            : "";

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}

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

/// <summary>
/// Adzuna API (https://developer.adzuna.com). Free keys are for evaluation and
/// personal research; Adzuna has no agency flag so the name heuristic is used.
/// </summary>
public sealed class AdzunaJobSource(HttpClient http, IOptions<AdzunaOptions> options, ILogger<AdzunaJobSource> log) : IJobSource
{
    private const int PageSize = 50;
    public JobSource Source => JobSource.Adzuna;
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(options.Value.AppId) && !string.IsNullOrWhiteSpace(options.Value.AppKey);

    public async Task<IReadOnlyList<JobListing>> SearchAsync(string keywords, string? location, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var results = new Dictionary<string, JobListing>();
        for (var page = 1; page <= options.Value.MaxPagesPerQuery; page++)
        {
            var url = $"https://api.adzuna.com/v1/api/jobs/gb/search/{page}" +
                      $"?app_id={Uri.EscapeDataString(options.Value.AppId!)}&app_key={Uri.EscapeDataString(options.Value.AppKey!)}" +
                      $"&results_per_page={PageSize}&what={Uri.EscapeDataString(keywords)}&max_days_old=30" +
                      (string.IsNullOrWhiteSpace(location) ? "" : $"&where={Uri.EscapeDataString(location)}") +
                      "&content-type=application/json";
            var items = await JobBoardPage.FetchAsync(
                http, new HttpRequestMessage(HttpMethod.Get, url), Parse, log, "Adzuna", keywords, ct);
            if (items is null) break;
            foreach (var l in items) results.TryAdd(l.ExternalId, l);
            if (items.Count < PageSize) break;
        }
        return results.Values.ToList();
    }

    public static IReadOnlyList<JobListing> Parse(JsonElement root)
    {
        if (!root.TryGetProperty("results", out var items) || items.ValueKind != JsonValueKind.Array) return [];
        return items.EnumerateArray().Select(j =>
        {
            var company = j.TryGetProperty("company", out var c) ? c.Str("display_name") ?? "" : "";
            var isContract = j.Str("contract_type") == "contract";
            return new JobListing
            {
                Source = JobSource.Adzuna,
                ExternalId = j.GetProperty("id").GetRawText().Trim('"'),
                Title = SourceText.Clean(j.Str("title")),
                Company = company,
                PosterType = AgencyDetector.Classify(company),
                Location = j.TryGetProperty("location", out var loc) ? loc.Str("display_name") ?? "" : "",
                SalaryMin = isContract ? AsDayRate(j.Dec("salary_min")) : j.Dec("salary_min"),
                SalaryMax = isContract ? AsDayRate(j.Dec("salary_max")) : j.Dec("salary_max"),
                SalaryIsPredicted = j.Str("salary_is_predicted") == "1",
                Description = SourceText.Clean(j.Str("description")),
                Url = SourceText.SafeUrl(j.Str("redirect_url")),
                PostedAt = DateTimeOffset.TryParse(j.Str("created"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out var created) ? created : null,
            };
        }).ToList();
    }

    /// <summary>Working days a year Adzuna multiplies a contract day rate by.</summary>
    private const decimal WorkingDays = 260m;

    /// <summary>
    /// Adzuna turns contract day rates into yearly figures (£400 a day becomes £104,000), which
    /// would read as six-figure salaries. A contract figure that is a whole day rate of £100 to
    /// £2,000 times 260 is turned back into that day rate, as Reed reports it.
    /// </summary>
    internal static decimal? AsDayRate(decimal? yearly)
    {
        if (yearly is not { } y) return null;
        var daily = y / WorkingDays;
        return daily is >= 100m and <= 2_000m && daily == decimal.Round(daily, 0) ? daily : y;
    }
}

internal static class JsonExtensions
{
    public static string? Str(this JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        } : null;

    public static decimal? Dec(this JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) && d > 0
            ? d
            : null;

    /// <summary>Reed dates are dd/MM/yyyy.</summary>
    public static DateTimeOffset? UkDate(this JsonElement e, string name) =>
        DateTime.TryParseExact(e.Str(name), "dd/MM/yyyy", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d)
            ? new DateTimeOffset(d, TimeSpan.Zero)
            : null;
}
