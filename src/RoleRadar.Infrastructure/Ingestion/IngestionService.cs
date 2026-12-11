using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Sources;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RoleRadar.Infrastructure.Ingestion;

public sealed class IngestionService(
    IEnumerable<IJobSource> sources,
    PostcodeTowns towns,
    ListingStore store,
    RoleRadarDbContext db,
    IOptions<RoleRadarOptions> options,
    TimeProvider clock,
    ILogger<IngestionService> log)
{
    public bool AnySourceConfigured => sources.Any(s => s.IsConfigured);

    public async Task<IngestionRun> RunAsync(CancellationToken ct)
    {
        var run = new IngestionRun { StartedAt = clock.GetUtcNow() };
        var configured = sources.Where(s => s.IsConfigured).ToList();
        run.Sources = string.Join(", ", configured.Select(s => s.Source));
        try
        {
            var fetched = new List<JobListing>();
            foreach (var source in configured)
            foreach (var category in Categories.All)
            foreach (var query in category.Searches)
            {
                var found = await source.SearchAsync(query, options.Value.Location, ct);
                log.LogInformation("{Source}: {Count} listings for '{Query}' ({Category})", source.Source, found.Count, query, category.Key);
                foreach (var l in found) l.SearchCategory = category.Key;
                fetched.AddRange(found);
            }

            // Searches overlap ("React developer" and "Front end developer"); the first search to find an advert keeps it.
            var unique = fetched.DistinctBy(l => l.SourceKey).ToList();
            var relevant = unique.Where(l => CategoryClassifier.Classify(l) is not null).ToList();
            var dropped = unique.Except(relevant).Select(l => l.Title).Distinct().ToList();
            log.LogInformation("Kept {Relevant} of {Fetched} adverts as tech roles; dropped {Dropped} off-topic titles, e.g. {Examples}",
                relevant.Count, unique.Count, dropped.Count, string.Join(" | ", dropped.Take(25)));
            await towns.ResolveAsync(relevant, ct);

            var result = await store.UpsertAsync(relevant, clock.GetUtcNow(), ct);
            run.Fetched = fetched.Count;
            run.Added = result.Added;
            run.Updated = result.Updated;

            var purged = await store.PurgeNotSeenSinceAsync(clock.GetUtcNow().AddDays(-options.Value.HistoryDays), ct);
            if (purged > 0) log.LogInformation("Deleted {Count} listings not seen for {Days} days", purged, options.Value.HistoryDays);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Ingestion failed");
            run.Error = ex.Message;
        }

        run.FinishedAt = clock.GetUtcNow();
        db.IngestionRuns.Add(run);
        await db.SaveChangesAsync(ct);
        return run;
    }
}
