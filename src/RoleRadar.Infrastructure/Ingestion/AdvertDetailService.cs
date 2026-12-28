using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Ingestion;

/// <summary>
/// Reads Reed's details for live adverts, in two groups (round 3, PR 01):
/// <list type="bullet">
/// <item><b>Unread</b>: never read in full, or read before the skills reader existed (never-read first, then those gone
/// quiet, then newest first). They get
/// <see cref="ReedOptions.UnreadSharePercent"/> of each run, plus up to <see cref="ReedOptions.MaxBackfillPerRun"/> extra
/// reads while there's a backlog, so they can't starve behind re-reads.</item>
/// <item><b>Re-reads</b>: adverts gone quiet (missing from recent searches) to see whether Reed has closed them (#165),
/// then those with no text fingerprint yet, then those last read over a week ago so their applications count stays
/// current.</item>
/// </list>
/// A failed call (a rate limit, say) is retried after a pause, honouring Reed's Retry-After; only several failures in a row
/// end the run. Each run is recorded as a <see cref="StepRun"/> so /status shows progress and why a run stopped.
/// Closed adverts aren't read again. Only what the details say is kept (pay period, contract type, expiry, apply link,
/// signal codes, the text's fingerprint), never the full text.
/// </summary>
public sealed class AdvertDetailService(
    RoleRadarDbContext db,
    ReedJobSource reed,
    IOptions<ReedOptions> options,
    IOptions<RoleRadarOptions> radar,
    TimeProvider clock,
    ILogger<AdvertDetailService> log)
{
    /// <summary>Failed calls in a row that end a run.</summary>
    public const int MaxFailuresInARow = 4;

    /// <summary>The longest wait between retries, whatever Reed asks for.</summary>
    public static readonly TimeSpan MaxRetryPause = TimeSpan.FromMinutes(2);

    /// <summary>Reads the adverts that are due; returns how many were read.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        var o = options.Value;
        if (!reed.IsConfigured || o.MaxDetailsPerRun <= 0) return 0;
        var started = clock.GetUtcNow();
        var due = await DueAsync(started, ct);

        int read = 0, signals = 0, closed = 0, failed = 0, inARow = 0;
        string? stopped = null;
        IReadOnlyList<string>? fields = null;
        for (var i = 0; i < due.Count;)
        {
            var listing = due[i];
            var result = await reed.DetailsAsync(listing.ExternalId, ct);
            if (result.Failed is { } reason)
            {
                failed++;
                if (++inARow >= MaxFailuresInARow)
                {
                    stopped = $"{MaxFailuresInARow} failed calls in a row (last: {reason}); the rest wait for the next poll";
                    break;
                }
                await Task.Delay(RetryPause(inARow, result.RetryAfter, o.DetailsRetryPauseSeconds), clock, ct);
                continue;   // the same advert again
            }
            inARow = 0;
            i++;
            var now = clock.GetUtcNow();
            fields ??= result.Fields.Count > 0 ? result.Fields : null;
            AdvertText.Apply(listing, result.Details, now);
            read++;
            if (!string.IsNullOrEmpty(listing.TextSignals)) signals++;
            if (listing.ClosedAt == now) closed++;
            if (read % 25 == 0) await db.SaveChangesAsync(ct);
        }

        db.StepRuns.Add(new StepRun
        {
            Step = StepRun.Details, StartedAt = started, FinishedAt = clock.GetUtcNow(),
            Due = due.Count, Done = read, Closed = closed, Failed = failed, Stopped = stopped,
        });
        await db.SaveChangesAsync(ct);
        // Field names only, never values: shows what Reed's details actually carry (an applications count, say).
        log.LogInformation("Reed details: read {Read} of {Due} adverts due, {Signals} with signals in the full text, {Closed} closed by Reed, {Failed} failed calls{Stopped}; fields: {Fields}",
            read, due.Count, signals, closed, failed, stopped is null ? "" : $"; stopped early: {stopped}",
            fields is null ? "none" : string.Join(", ", fields));
        return read;
    }

    /// <summary>The adverts to read this run: unread first, up to their share (or more while there's a backlog), then re-reads.</summary>
    private async Task<List<JobListing>> DueAsync(DateTimeOffset now, CancellationToken ct)
    {
        var o = options.Value;
        var liveFrom = now.AddDays(-radar.Value.LiveWindowDays);
        var staleBefore = now.AddDays(-o.RefreshDetailsAfterDays);
        var quietBefore = now.AddHours(-o.RecheckQuietAfterHours);
        var live = db.Listings.Where(l => l.Source == JobSource.Reed && l.LastSeenAt >= liveFrom && l.ClosedAt == null);

        var unread = await live
            .Where(l => l.DetailsReadAt == null || l.SkillNeeds == null)
            .OrderBy(l => l.DetailsReadAt != null)
            .ThenBy(l => !(l.LastSeenAt < quietBefore && l.DetailsReadAt < l.LastSeenAt))   // quiet ones may have closed
            .ThenByDescending(l => l.FirstSeenAt)
            .Take(o.MaxDetailsPerRun + Math.Max(0, o.MaxBackfillPerRun))
            .ToListAsync(ct);
        var rereads = await live
            .Where(l => l.DetailsReadAt != null && l.SkillNeeds != null
                        && (l.DetailsReadAt < staleBefore || l.Fingerprint == null
                            || (l.LastSeenAt < quietBefore && l.DetailsReadAt < l.LastSeenAt)))   // quiet, not re-read since
            .OrderBy(l => !(l.LastSeenAt < quietBefore && l.DetailsReadAt < l.LastSeenAt))
            .ThenBy(l => l.Fingerprint != null)
            .ThenBy(l => l.DetailsReadAt)
            .Take(o.MaxDetailsPerRun)
            .ToListAsync(ct);

        var (takeUnread, takeRereads) = Split(unread.Count, rereads.Count, o.MaxDetailsPerRun, o.UnreadSharePercent, o.MaxBackfillPerRun);
        return [.. unread.Take(takeUnread), .. rereads.Take(takeRereads)];
    }

    /// <summary>
    /// How many of each group to read. Unread adverts get their share of <paramref name="cap"/> (or more of it when there
    /// are too few re-reads to fill the rest), and up to <paramref name="backfill"/> extra while some are still waiting;
    /// re-reads get what's left of the cap.
    /// </summary>
    public static (int Unread, int Rereads) Split(int unread, int rereads, int cap, int unreadPercent, int backfill)
    {
        var share = (int)Math.Ceiling(cap * Math.Clamp(unreadPercent, 0, 100) / 100.0);
        var unreadInCap = Math.Min(unread, Math.Max(share, cap - rereads));
        var rereadsInCap = Math.Min(rereads, cap - unreadInCap);
        var extra = Math.Min(unread - unreadInCap, Math.Max(0, backfill));
        return (unreadInCap + extra, rereadsInCap);
    }

    /// <summary>The wait before retrying: the base pause doubled per failure, or Reed's Retry-After when longer, at most two minutes.</summary>
    public static TimeSpan RetryPause(int failuresInARow, TimeSpan? retryAfter, int baseSeconds)
    {
        var backoff = TimeSpan.FromSeconds(baseSeconds * Math.Pow(2, Math.Max(0, failuresInARow - 1)));
        var wait = retryAfter is { } asked && asked > backoff ? asked : backoff;
        return wait < MaxRetryPause ? wait : MaxRetryPause;
    }
}
