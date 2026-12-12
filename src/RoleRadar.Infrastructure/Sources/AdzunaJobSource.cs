using System.Globalization;
using System.Text.Json;
using RoleRadar.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Sources;

public sealed class AdzunaOptions
{
    public string? AppId { get; set; }
    public string? AppKey { get; set; }
    public int MaxPagesPerQuery { get; set; } = 4;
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

    public async Task<SearchResult> SearchAsync(string keywords, string? location, CancellationToken ct)
    {
        if (!IsConfigured) return SearchResult.Empty;
        var results = new Dictionary<string, JobListing>();
        var retries = 0;
        string? error = null;
        for (var page = 1; page <= options.Value.MaxPagesPerQuery; page++)
        {
            var url = $"https://api.adzuna.com/v1/api/jobs/gb/search/{page}" +
                      $"?app_id={Uri.EscapeDataString(options.Value.AppId!)}&app_key={Uri.EscapeDataString(options.Value.AppKey!)}" +
                      $"&results_per_page={PageSize}&what={Uri.EscapeDataString(keywords)}&max_days_old=30" +
                      (string.IsNullOrWhiteSpace(location) ? "" : $"&where={Uri.EscapeDataString(location)}") +
                      "&content-type=application/json";
            var items = await JobBoardPage.FetchAsync(
                http, new HttpRequestMessage(HttpMethod.Get, url), Parse, log, "Adzuna", keywords, ct);
            retries += items.Retries;
            if (items.Listings is null)
            {
                error = items.Error;
                break;
            }
            foreach (var l in items.Listings) results.TryAdd(l.ExternalId, l);
            if (items.Listings.Count < PageSize) break;
        }
        return new(results.Values.ToList(), retries, error);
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
        return daily is >= 100m and <= Pay.DayRateCeiling && daily == decimal.Round(daily, 0) ? daily : y;
    }
}
