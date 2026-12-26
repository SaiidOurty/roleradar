using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Ingestion;

/// <summary>
/// Checks live adverts' pages on reed.co.uk about once a day (fix prompt round 2, PR 4; round 3, PR 02). Reed's search
/// keeps returning some adverts after it has taken them down, and its details call can still answer for them, but their
/// page answers 404: that closes the advert (<see cref="AdvertClosure.Record"/>), so its role drops out of the live roles.
/// <para>
/// The riskiest adverts are checked first (<see cref="Order"/>): ones missing from searches for a day, ones posted many
/// times over by the same advertiser, and ones over 30 days old; then pages never checked, then the longest since a check.
/// When Reed asks us to wait (Retry-After), we wait. A few answers in a row that say nothing (a block, a rate limit with no
/// wait given, a timeout) end the run, so a refusing site isn't hammered. Each run is recorded as a <see cref="StepRun"/>
/// for /status.
/// </para>
/// </summary>
public sealed class AdvertPageCheckService(
    RoleRadarDbContext db,
    AdvertPageChecker pages,
    IOptions<ReedOptions> options,
    IOptions<RoleRadarOptions> radar,
    TimeProvider clock,
    ILogger<AdvertPageCheckService> log)
{
    /// <summary>Answers in a row that say nothing before the run stops.</summary>
    public const int MaxNoAnswersInARow = 3;

    /// <summary>The longest Retry-After we wait for; longer means the run stops and tries next poll.</summary>
    public static readonly TimeSpan MaxRetryAfter = TimeSpan.FromMinutes(2);

    /// <summary>Same-titled live adverts from one advertiser that count as "posted many times over".</summary>
    public const int ManyCopies = 5;

    /// <summary>An advert this old is more likely to have been taken down.</summary>
    public const int OldAfterDays = 30;

    /// <summary>Checks the pages that are due; returns how many adverts were closed.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        if (options.Value.MaxPageChecksPerRun <= 0) return 0;
        var started = clock.GetUtcNow();
        var liveFrom = started.AddDays(-radar.Value.LiveWindowDays);
        var checkedBefore = started.AddHours(-options.Value.RecheckPagesAfterHours);
        var live = await db.Listings
            .Where(l => l.Source == JobSource.Reed && l.LastSeenAt >= liveFrom && l.ClosedAt == null && l.Url != "")
            .ToListAsync(ct);
        var due = Order(live.Where(l => l.PageCheckedAt == null || l.PageCheckedAt < checkedBefore), live, started,
                started.AddHours(-options.Value.RecheckQuietAfterHours))
            .Take(options.Value.MaxPageChecksPerRun)
            .ToList();

        int checkedCount = 0, closed = 0, noAnswers = 0, inARow = 0;
        string? stopped = null;
        for (var i = 0; i < due.Count;)
        {
            var listing = due[i];
            var answer = await pages.CheckAsync(listing.Url, ct);
            var check = AdvertClosure.FromStatus(answer.Status);
            if (check == PageCheck.NoAnswer)
            {
                noAnswers++;
                if (++inARow >= MaxNoAnswersInARow)
                {
                    stopped = $"{MaxNoAnswersInARow} answers in a row said nothing (last: {Describe(answer.Status)}); the rest wait for the next poll";
                    break;
                }
                if (answer.RetryAfter is { } wait)
                {
                    if (wait > MaxRetryAfter)
                    {
                        stopped = $"Reed asked us to wait {wait.TotalMinutes:0} minutes; the rest wait for the next poll";
                        break;
                    }
                    await Task.Delay(wait, clock, ct);
                    continue;   // the same page again, once Reed is ready
                }
                i++;
                continue;
            }
            inARow = 0;
            i++;
            AdvertClosure.Record(listing, check, clock.GetUtcNow());
            checkedCount++;
            if (check == PageCheck.Gone) closed++;
            if (checkedCount % 50 == 0) await db.SaveChangesAsync(ct);
        }

        db.StepRuns.Add(new StepRun
        {
            Step = StepRun.Pages, StartedAt = started, FinishedAt = clock.GetUtcNow(),
            Due = due.Count, Done = checkedCount, Closed = closed, Failed = noAnswers, Stopped = stopped,
        });
        await db.SaveChangesAsync(ct);
        if (due.Count > 0)
            log.LogInformation("Advert pages: checked {Checked} of {Due} due, {Closed} gone from Reed and closed, {Blocked} said nothing{Stopped}",
                checkedCount, due.Count, closed, noAnswers, stopped is null ? "" : $"; stopped early: {stopped}");
        return closed;
    }

    /// <summary>
    /// The order to check pages in: riskiest first (missing from searches for a while, one of many same-titled adverts
    /// from one advertiser, over <see cref="OldAfterDays"/> days old; each counts once), then pages never checked, then
    /// the longest since a check, then the oldest advert.
    /// </summary>
    /// <param name="due">The adverts whose page is due a check.</param>
    /// <param name="live">Every live advert, to count each advertiser's copies of a title.</param>
    public static IEnumerable<JobListing> Order(IEnumerable<JobListing> due, IReadOnlyCollection<JobListing> live, DateTimeOffset now, DateTimeOffset quietBefore)
    {
        var copies = live.GroupBy(CopyKey).ToDictionary(g => g.Key, g => g.Count());
        var oldBefore = now.AddDays(-OldAfterDays);
        int Risk(JobListing l) =>
            (l.LastSeenAt < quietBefore ? 1 : 0)
            + (copies.GetValueOrDefault(CopyKey(l)) >= ManyCopies ? 1 : 0)
            + (l.FirstSeenAt < oldBefore ? 1 : 0);
        return due
            .OrderByDescending(Risk)
            .ThenBy(l => l.PageCheckedAt != null)
            .ThenBy(l => l.PageCheckedAt)
            .ThenBy(l => l.FirstSeenAt);
    }

    private static (string, string) CopyKey(JobListing l) =>
        (l.Company.Trim().ToLowerInvariant(), l.Title.Trim().ToLowerInvariant());

    private static string Describe(int? status) => status is { } s ? $"Reed answered {s}" : "no answer";
}
