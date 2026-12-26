using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Infrastructure.Companies;

public sealed class CompaniesHouseOptions
{
    /// <summary>Free REST key from developer.company-information.service.gov.uk. Checks are off without one.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Advertisers looked up per run: each takes one or two calls, and the API allows 600 calls per 5 minutes.</summary>
    public int MaxChecksPerRun { get; set; } = 300;

    public int RecheckAfterDays { get; set; } = 30;

    /// <summary>
    /// An advertiser not found on the register is looked up again after this many days (round 3, PR 06): a new company
    /// registers, or a better name rule (trading names, "Noir" is "Noir Consulting Limited") now finds it.
    /// </summary>
    public int RecheckUnmatchedAfterDays { get; set; } = 7;
}

/// <summary>Thin client for the Companies House public data API.</summary>
public sealed class CompaniesHouseClient(HttpClient http, IOptions<CompaniesHouseOptions> options, ILogger<CompaniesHouseClient> log)
{
    public static readonly Uri BaseAddress = new("https://api.company-information.service.gov.uk/");

    // 600 calls per 5 minutes is one every 0.5 s; a little slower leaves room for retries.
    private static readonly TimeSpan PauseBetweenCalls = TimeSpan.FromMilliseconds(550);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.ApiKey);

    /// <summary>Companies whose name matches the search; null when the API failed or is rate limiting us.</summary>
    public async Task<IReadOnlyList<CompanyCandidate>?> SearchAsync(string name, CancellationToken ct)
    {
        using var doc = await GetAsync($"search/companies?q={Uri.EscapeDataString(name)}&items_per_page=20", ct);
        if (doc is null) return null;
        return ParseSearch(doc.RootElement);
    }

    /// <summary>The company's SIC codes, comma-separated; null if the profile couldn't be read.</summary>
    public async Task<string?> SicCodesAsync(string number, CancellationToken ct)
    {
        using var doc = await GetAsync($"company/{Uri.EscapeDataString(number)}", ct);
        return doc is null ? null : ParseSicCodes(doc.RootElement);
    }

    public static IReadOnlyList<CompanyCandidate> ParseSearch(JsonElement root)
    {
        if (!root.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return [];
        var found = new List<CompanyCandidate>();
        foreach (var item in items.EnumerateArray())
        {
            var number = Str(item, "company_number");
            var name = Str(item, "title");
            if (number is null || name is null) continue;
            var locality = item.TryGetProperty("address", out var address) && address.ValueKind == JsonValueKind.Object
                ? Str(address, "locality") : null;
            found.Add(new CompanyCandidate(number, name, Str(item, "company_status") ?? "",
                Date(item, "date_of_creation"), Date(item, "date_of_cessation"), locality));
        }
        return found;
    }

    public static string? ParseSicCodes(JsonElement root) =>
        root.TryGetProperty("sic_codes", out var codes) && codes.ValueKind == JsonValueKind.Array
            ? string.Join(',', codes.EnumerateArray().Select(c => c.GetString()).OfType<string>())
            : "";

    private async Task<JsonDocument?> GetAsync(string path, CancellationToken ct)
    {
        await Task.Delay(PauseBetweenCalls, ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(BaseAddress, path));
        // The key is the Basic-auth user name, with no password.
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes($"{options.Value.ApiKey}:")));
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return JsonDocument.Parse("{}");
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("Companies House returned {Status} for {Path}", (int)response.StatusCode, path.Split('?')[0]);
                return null;
            }
            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            log.LogWarning("Companies House request failed: {Message}", ex.Message);
            return null;
        }
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static DateOnly? Date(JsonElement e, string name) =>
        DateOnly.TryParse(Str(e, name), System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
}

/// <summary>
/// Looks advertisers up on Companies House and caches what it finds for a month. Advertisers on live
/// roles go first, busiest first, so the roles people see are covered before the history.
/// </summary>
public sealed class CompanyCheckService(
    RoleRadarDbContext db,
    CompaniesHouseClient client,
    IOptions<CompaniesHouseOptions> options,
    IOptions<RoleRadarOptions> radar,
    TimeProvider clock,
    ILogger<CompanyCheckService> log)
{
    public bool IsConfigured => client.IsConfigured;

    /// <summary>Checks the advertisers that are due; returns how many were checked.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        if (!client.IsConfigured) return 0;
        var now = clock.GetUtcNow();
        var liveFrom = now.AddDays(-radar.Value.LiveWindowDays);
        var recheckBefore = now.AddDays(-options.Value.RecheckAfterDays);

        // Grouped in memory: advertiser names are normalised by Text.PosterKey, which SQL can't run. Two columns only.
        var advertisers = (await db.Listings.AsNoTracking().Select(l => new { l.Company, l.LastSeenAt }).ToListAsync(ct))
            .Where(l => !string.IsNullOrWhiteSpace(l.Company))
            .GroupBy(l => Text.PosterKey(l.Company))
            .Where(g => g.Key.Length > 0)
            .Select(g => (Key: g.Key, Name: g.CountBy(l => l.Company).MaxBy(kv => kv.Value).Key,
                Live: g.Any(l => l.LastSeenAt >= liveFrom), Adverts: g.Count()))
            .ToList();
        // A stored dissolved match is from before those were ruled out: check it again now.
        // An unmatched name is due sooner (round 3, PR 06): a stored "due from" time per advertiser.
        var unmatchedSooner = TimeSpan.FromDays(options.Value.RecheckAfterDays - options.Value.RecheckUnmatchedAfterDays);
        var checkedAt = (await db.Companies.AsNoTracking().Select(c => new { c.PosterKey, c.CheckedAt, c.Status, c.Found }).ToListAsync(ct))
            .ToDictionary(c => c.PosterKey, c => CompanyChecks.IsClosedStatus(c.Status) ? DateTimeOffset.MinValue
                : c.Found ? c.CheckedAt : c.CheckedAt - unmatchedSooner);

        var allDue = advertisers
            .Where(a => !checkedAt.TryGetValue(a.Key, out var at) || at < recheckBefore)
            .OrderByDescending(a => a.Live).ThenByDescending(a => a.Adverts)
            .ToList();
        var due = allDue.Take(options.Value.MaxChecksPerRun).ToList();
        if (due.Count == 0) return 0;

        int done = 0, found = 0;
        foreach (var (key, name, _, _) in due)
        {
            var candidates = await client.SearchAsync(name, ct);
            if (candidates is null) break;   // API trouble or rate limit: try the rest next run
            var match = CompanyChecks.BestMatch(name, candidates);
            var record = await db.Companies.FindAsync([key], ct) ?? db.Companies.Add(new CompanyRecord { PosterKey = key }).Entity;
            record.CheckedAt = now;
            record.Found = match is not null;
            record.Number = match?.Number;
            record.Name = match?.Name;
            record.Status = match?.Status;
            record.IncorporatedOn = match?.IncorporatedOn;
            record.CeasedOn = match?.CeasedOn;
            record.Locality = match?.Locality;
            record.SicCodes = match is null ? null : await client.SicCodesAsync(match.Number, ct);
            done++;
            if (match is not null) found++;
            if (done % 25 == 0) await db.SaveChangesAsync(ct);
        }
        await db.SaveChangesAsync(ct);
        log.LogInformation("Companies House: checked {Checked} advertisers, matched {Found}; {Left} still due",
            done, found, allDue.Count - done);
        return done;
    }
}
