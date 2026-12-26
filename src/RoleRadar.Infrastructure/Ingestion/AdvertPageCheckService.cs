using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Ingestion;

/// <summary>
/// Checks live adverts' pages on reed.co.uk once a day (fix prompt round 2, PR 4). Reed's search keeps returning some
/// adverts after it has taken them down, and its details call can still answer for them, but their page answers 404:
/// that closes the advert (<see cref="AdvertClosure.Record"/>), so its role drops out of the live roles. Pages never
/// checked come first, then the longest since a check; a capped number per poll. A few answers in a row that say
/// nothing (a block or a rate limit) end the run, so a refusing site isn't hammered.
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

    /// <summary>Checks the pages that are due; returns how many adverts were closed.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        if (options.Value.MaxPageChecksPerRun <= 0) return 0;
        var now = clock.GetUtcNow();
        var liveFrom = now.AddDays(-radar.Value.LiveWindowDays);
        var checkedBefore = now.AddHours(-options.Value.RecheckPagesAfterHours);
        var due = await db.Listings
            .Where(l => l.Source == JobSource.Reed && l.LastSeenAt >= liveFrom && l.ClosedAt == null && l.Url != ""
                        && (l.PageCheckedAt == null || l.PageCheckedAt < checkedBefore))
            .OrderBy(l => l.PageCheckedAt != null)
            .ThenBy(l => l.PageCheckedAt)
            .ThenBy(l => l.FirstSeenAt)
            .Take(options.Value.MaxPageChecksPerRun)
            .ToListAsync(ct);

        int checkedCount = 0, closed = 0, noAnswers = 0;
        foreach (var listing in due)
        {
            var check = AdvertClosure.FromStatus(await pages.StatusAsync(listing.Url, ct));
            if (check == PageCheck.NoAnswer)
            {
                if (++noAnswers >= MaxNoAnswersInARow)
                {
                    log.LogWarning("Advert page checks stopped after {NoAnswers} answers in a row that said nothing; the rest wait for the next poll", noAnswers);
                    break;
                }
                continue;
            }
            noAnswers = 0;
            AdvertClosure.Record(listing, check, now);
            checkedCount++;
            if (check == PageCheck.Gone) closed++;
            if (checkedCount % 50 == 0) await db.SaveChangesAsync(ct);
        }
        await db.SaveChangesAsync(ct);
        if (due.Count > 0)
            log.LogInformation("Advert pages: checked {Checked} of {Due} due, {Closed} gone from Reed and closed", checkedCount, due.Count, closed);
        return closed;
    }
}
