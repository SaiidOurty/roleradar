using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;

namespace RoleRadar.Infrastructure.Companies;

/// <summary>
/// Reads the Home Office register of licensed sponsors (workers), published on GOV.UK every working day as a CSV
/// under a new address each time. The publication page's content API names the current file.
/// </summary>
public sealed class VisaSponsorClient(HttpClient http, TimeProvider clock, ILogger<VisaSponsorClient> log)
{
    public const string PublicationUrl = "https://www.gov.uk/api/content/government/publications/register-of-licensed-sponsors-workers";

    /// <summary>The current register's CSV address and date, or null when GOV.UK can't be read.</summary>
    public async Task<(Uri Csv, DateOnly Date)?> LatestAsync(CancellationToken ct = default)
    {
        try
        {
            using var doc = JsonDocument.Parse(await http.GetStringAsync(PublicationUrl, ct));
            return ParseLatest(doc.RootElement, clock.GetUtcNow());
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning(ex, "Could not read the visa sponsor register's GOV.UK page");
            return null;
        }
    }

    /// <summary>Only HTTPS on gov.uk itself or one of its subdomains: "notgov.uk" ends with "gov.uk" too.</summary>
    internal static bool IsGovUk(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps &&
        (uri.Host.Equals("gov.uk", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".gov.uk", StringComparison.OrdinalIgnoreCase));

    /// <param name="now">The date used when the page doesn't say when it was last updated.</param>
    public static (Uri Csv, DateOnly Date)? ParseLatest(JsonElement page, DateTimeOffset now)
    {
        if (!page.TryGetProperty("details", out var details) || !details.TryGetProperty("attachments", out var attachments)) return null;
        foreach (var a in attachments.EnumerateArray())
        {
            var type = a.TryGetProperty("content_type", out var t) ? t.GetString() : null;
            var url = a.TryGetProperty("url", out var u) ? u.GetString() : null;
            if (type == "text/csv" && Uri.TryCreate(url, UriKind.Absolute, out var csv) && IsGovUk(csv))
            {
                var updated = page.TryGetProperty("public_updated_at", out var p) && p.TryGetDateTimeOffset(out var at) ? at : now;
                return (csv, DateOnly.FromDateTime(updated.UtcDateTime));
            }
        }
        return null;
    }

    /// <summary>The register's lines, streamed: the file is around 11 MB.</summary>
    public async IAsyncEnumerable<string> LinesAsync(Uri csv, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        using var response = await http.GetAsync(csv, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        while (await reader.ReadLineAsync(ct) is { } line) yield return line;
    }
}

/// <summary>
/// Keeps the register entries that match Role Radar's advertisers. The whole register (140,000 organisations) is
/// read once per new edition and only the matches are stored.
/// </summary>
public sealed class VisaSponsorService(RoleRadarDbContext db, VisaSponsorClient client, ILogger<VisaSponsorService> log)
{
    /// <summary>Matches advertisers against a newly published register; returns whether anything was read.</summary>
    public async Task<bool> RefreshAsync(CancellationToken ct = default)
    {
        if (await client.LatestAsync(ct) is not { } latest) return false;
        var lastRead = await db.VisaSponsorReads.AsNoTracking().OrderByDescending(r => r.ListedOn).Select(r => r.ListedOn).FirstOrDefaultAsync(ct);
        if (lastRead >= latest.Date) return false;

        var lines = new List<string>();
        await foreach (var line in client.LinesAsync(latest.Csv, ct)) lines.Add(line);
        await StoreAsync(lines, latest.Date, ct);
        return true;
    }

    /// <summary>
    /// Replaces the stored matches with those from one edition of the register, all or nothing; returns how many matched.
    /// <list type="bullet">
    /// <item>The slow work (indexing the 140,000-line register, reading the advertisers) is done first, so the transaction
    /// spans only the delete, insert and save. The register itself was downloaded before this is called.</item>
    /// <item>Any failure rolls the whole swap back: the previous edition stays, never an empty or half-written table.</item>
    /// <item>Two swaps can't interleave into a mixed result: the transaction is serializable, so the database makes them
    /// act as if one ran after the other and fails the one that can't, which rolls back whole. (At the default isolation
    /// two editions swapped at once both commit: each delete misses the other's new rows. Only the ingestion worker calls
    /// this, one step at a time, so a race takes two app instances; a failed swap is read again at the next poll.)</item>
    /// </list>
    /// </summary>
    public async Task<int> StoreAsync(IEnumerable<string> csvLines, DateOnly listedOn, CancellationToken ct = default)
    {
        var register = VisaSponsors.Index(csvLines, listedOn);
        var advertisers = (await db.Listings.AsNoTracking().Select(l => l.Company).Distinct().ToListAsync(ct))
            .Select(VisaSponsors.Key).Where(k => k.Length > 0).ToHashSet();
        var matches = advertisers.Select(k => register.GetValueOrDefault(k)).OfType<VisaSponsor>().ToList();

        await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            try
            {
                await db.VisaSponsors.ExecuteDeleteAsync(ct);
                db.VisaSponsors.AddRange(matches);
                db.VisaSponsorReads.Add(new VisaSponsorRead { ListedOn = listedOn, Organisations = register.Count, Matched = matches.Count });
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (Exception ex)
            {
                // Disposing the uncommitted transaction rolls the delete and inserts back. The rows added here are forgotten
                // too, or the next save on this context would try to insert them again.
                foreach (var entry in db.ChangeTracker.Entries().Where(e => e.Entity is VisaSponsor or VisaSponsorRead).ToList())
                    entry.State = EntityState.Detached;
                if (!ct.IsCancellationRequested)
                    log.LogError(ex, "Visa sponsor register {Date}: storing {Matched} matches failed and was rolled back; the previous edition is kept",
                        listedOn.ToString("yyyy-MM-dd"), matches.Count);
                throw;
            }
        }
        log.LogInformation("Visa sponsor register {Date}: {Count} organisations, {Matched} of {Advertisers} advertisers listed",
            listedOn, register.Count, matches.Count, advertisers.Count);
        return matches.Count;
    }

    /// <summary>The last register read, for the status page.</summary>
    public Task<VisaSponsorRead?> LastReadAsync(CancellationToken ct = default) =>
        db.VisaSponsorReads.AsNoTracking().OrderByDescending(r => r.ListedOn).FirstOrDefaultAsync(ct);
}

/// <summary>One edition of the register that was read.</summary>
public sealed class VisaSponsorRead
{
    public DateOnly ListedOn { get; set; }
    public int Organisations { get; set; }
    public int Matched { get; set; }
}
