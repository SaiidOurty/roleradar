using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Ingestion;

/// <summary>
/// Reads Reed's details for live adverts not yet read (newest first), then for adverts that have gone quiet (missing from
/// recent searches) to see whether Reed has closed them (#165), then for those last read over a week ago so their
/// applications count stays current; a capped number per poll. Closed adverts aren't read again.
/// Only what the details say is kept (pay period, contract type, expiry, apply link, signal codes, the text's fingerprint),
/// never the full text. Adverts read before a reader was added (no skills or no fingerprint yet) are read again.
/// </summary>
public sealed class AdvertDetailService(
    RoleRadarDbContext db,
    ReedJobSource reed,
    IOptions<ReedOptions> options,
    IOptions<RoleRadarOptions> radar,
    TimeProvider clock,
    ILogger<AdvertDetailService> log)
{
    /// <summary>Reads the adverts that are due; returns how many were read.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        if (!reed.IsConfigured || options.Value.MaxDetailsPerRun <= 0) return 0;
        var now = clock.GetUtcNow();
        var liveFrom = now.AddDays(-radar.Value.LiveWindowDays);
        var staleBefore = now.AddDays(-options.Value.RefreshDetailsAfterDays);
        var quietBefore = now.AddHours(-options.Value.RecheckQuietAfterHours);
        var due = await db.Listings
            .Where(l => l.Source == JobSource.Reed && l.LastSeenAt >= liveFrom && l.ClosedAt == null
                        && (l.DetailsReadAt == null || l.DetailsReadAt < staleBefore || l.SkillNeeds == null || l.Fingerprint == null
                            || (l.LastSeenAt < quietBefore && l.DetailsReadAt < l.LastSeenAt)))   // quiet, not re-read since
            .OrderBy(l => l.DetailsReadAt != null)
            .ThenBy(l => !(l.LastSeenAt < quietBefore && l.DetailsReadAt < l.LastSeenAt))
            .ThenBy(l => l.DetailsReadAt)
            .ThenByDescending(l => l.FirstSeenAt)
            .Take(options.Value.MaxDetailsPerRun)
            .ToListAsync(ct);

        int read = 0, signals = 0, closed = 0;
        IReadOnlyList<string>? fields = null;
        foreach (var listing in due)
        {
            var result = await reed.DetailsAsync(listing.ExternalId, ct);
            if (result is null) break;   // API trouble or a rate limit: the rest wait for the next poll
            fields ??= result.Fields.Count > 0 ? result.Fields : null;
            AdvertText.Apply(listing, result.Details, now);
            read++;
            if (!string.IsNullOrEmpty(listing.TextSignals)) signals++;
            if (listing.ClosedAt == now) closed++;
            if (read % 25 == 0) await db.SaveChangesAsync(ct);
        }
        await db.SaveChangesAsync(ct);
        if (read > 0)
        {
            // Field names only, never values: shows what Reed's details actually carry (an applications count, say).
            log.LogInformation("Reed details: read {Read} of {Due} adverts due, {Signals} with signals in the full text, {Closed} closed by Reed; fields: {Fields}",
                read, due.Count, signals, closed, fields is null ? "none" : string.Join(", ", fields));
        }
        return read;
    }
}
