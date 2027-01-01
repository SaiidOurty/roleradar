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
    /// <summary>
    /// After this many of one board's searches fail in a row, its remaining searches this run are skipped (and counted as
    /// failed): a board that is down would otherwise be retried search after search for hours. A search that works resets
    /// the count, and other boards are unaffected.
    /// </summary>
    public const int FailuresInARowBeforeSkipping = 3;

    /// <summary>Longest <see cref="IngestionRun.Error"/> kept.</summary>
    public const int MaxErrorLength = 500;

    public bool AnySourceConfigured => sources.Any(s => s.IsConfigured);

    /// <summary>
    /// Runs every search on every configured board and stores what arrived. A failed search costs only itself: the listings
    /// from every other search, and from the failed one's pages that did arrive, are stored. Only the app shutting down throws.
    /// </summary>
    public async Task<IngestionRun> RunAsync(CancellationToken ct)
    {
        var run = new IngestionRun { StartedAt = clock.GetUtcNow() };
        var configured = sources.Where(s => s.IsConfigured).ToList();
        run.Sources = string.Join(", ", configured.Select(s => s.Source));
        var problems = new List<string>();
        try
        {
            var fetched = new List<JobListing>();
            var boardReads = new List<(IEmployerBoardSource Source, EmployerBoard Board, IReadOnlySet<string>? Listed)>();
            foreach (var source in configured)
                fetched.AddRange(source is IEmployerBoardSource boards
                    ? await ReadBoardsAsync(boards, run, problems, boardReads, ct)
                    : await SearchBoardAsync(source, run, problems, ct));
            run.Fetched = fetched.Count;

            // Employers' own boards list every open advert, so one they stopped listing is closed (round 4, PR 16). Before the
            // store, so an advert listed again is reopened and counts as seen.
            foreach (var (source, board, listed) in boardReads)
            {
                var closed = await store.ReconcileBoardAsync(source.Source, board.Board, listed, clock.GetUtcNow(), ct);
                if (closed > 0) log.LogInformation("{Source} {Board}: closed {Count} adverts no longer listed", source.Source, board.Board, closed);
            }

            // Searches overlap ("React developer" and "Front end developer"); the first search to find an advert keeps it.
            var unique = fetched.DistinctBy(l => l.SourceKey).ToList();
            var relevant = unique.Where(l => CategoryClassifier.Classify(l) is not null).ToList();
            var dropped = unique.Except(relevant).Select(l => l.Title).Distinct().ToList();
            log.LogInformation("Kept {Relevant} of {Fetched} adverts as tech roles; dropped {Dropped} off-topic titles, e.g. {Examples}",
                relevant.Count, unique.Count, dropped.Count, string.Join(" | ", dropped.Take(25)));
            await towns.ResolveAsync(relevant, ct);

            var result = await store.UpsertAsync(relevant, clock.GetUtcNow(), ct);
            run.Added = result.Added;
            run.Updated = result.Updated;

            // The purge removes adverts unseen for the whole history window, so a partial run can't remove anything a complete
            // one wouldn't. A run where every search failed saw nothing at all, so it leaves the stored adverts alone.
            if (run.SearchesSucceeded > 0)
            {
                var purged = await store.PurgeNotSeenSinceAsync(clock.GetUtcNow().AddDays(-options.Value.HistoryDays), ct);
                if (purged > 0) log.LogInformation("Deleted {Count} listings not seen for {Days} days", purged, options.Value.HistoryDays);
            }

            run.Outcome = run.SearchesFailed == 0 ? IngestionOutcome.Complete
                : run.SearchesSucceeded == 0 ? IngestionOutcome.Failed
                : IngestionOutcome.Partial;
            run.Error = Summary(problems);
        }
        // Only our own token cancelling means shutdown. An HttpClient timeout throws TaskCanceledException too, and that is
        // a failed run to record, not a reason to stop.
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogError(ex, "Ingestion failed");
            // Whatever failed to save is still tracked, and would fail this run's own record too, leaving no trace of the
            // failure on /status (#332). Nothing tracked was saved, so dropping it loses nothing.
            db.ChangeTracker.Clear();
            run.Outcome = IngestionOutcome.Failed;
            run.Error = Truncate(ex.Message);
        }

        run.FinishedAt = clock.GetUtcNow();
        db.IngestionRuns.Add(run);
        await db.SaveChangesAsync(ct);
        return run;
    }

    /// <summary>Every search on one board, in order, counting each into the run; returns the listings that arrived.</summary>
    private async Task<List<JobListing>> SearchBoardAsync(IJobSource source, IngestionRun run, List<string> problems, CancellationToken ct)
    {
        var found = new List<JobListing>();
        var firstProblem = problems.Count;
        int failedInARow = 0, skipped = 0;
        foreach (var category in Categories.All)
        foreach (var query in category.Searches)
        {
            if (failedInARow >= FailuresInARowBeforeSkipping)
            {
                skipped++;
                continue;
            }

            var result = await SearchOnceAsync(source, query, ct);
            run.Retries += result.Retries;
            foreach (var l in result.Listings) l.SearchCategory = category.Key;
            found.AddRange(result.Listings);

            if (result.Complete)
            {
                run.SearchesSucceeded++;
                failedInARow = 0;
                log.LogInformation("{Source}: {Count} listings for '{Query}' ({Category})", source.Source, result.Listings.Count, query, category.Key);
            }
            else
            {
                run.SearchesFailed++;
                failedInARow++;
                problems.Add($"{source.Source} '{query}': {result.Error}" + (result.Retries > 0 ? $" after {result.Retries} retries" : ""));
                log.LogWarning("{Source}: search '{Query}' ({Category}) failed ({Reason}) after {Retries} retries; kept {Count} listings from the pages that arrived",
                    source.Source, query, category.Key, result.Error, result.Retries, result.Listings.Count);
            }
        }

        if (skipped > 0)
        {
            run.SearchesFailed += skipped;
            problems.Insert(firstProblem, $"{source.Source}: {skipped} searches skipped after {FailuresInARowBeforeSkipping} failed in a row");
            log.LogWarning("{Source}: skipped its last {Skipped} searches after {Failures} failed in a row", source.Source, skipped, FailuresInARowBeforeSkipping);
        }
        return found;
    }

    /// <summary>
    /// Every board of an employer-board source, one request each, counted into the run like searches. A failed board
    /// costs only itself; its stored adverts stay open for a day (<see cref="EmployerBoards.KeepWhenUnread"/>).
    /// </summary>
    private async Task<List<JobListing>> ReadBoardsAsync(IEmployerBoardSource source, IngestionRun run, List<string> problems,
        List<(IEmployerBoardSource, EmployerBoard, IReadOnlySet<string>?)> reads, CancellationToken ct)
    {
        var found = new List<JobListing>();
        foreach (var board in source.Boards)
        {
            BoardRead read;
            try
            {
                read = await source.ReadAsync(board, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogError(ex, "{Source}: board {Board} threw", source.Source, board.Board);
                read = BoardRead.Failed(JobBoardPage.Reason(ex) ?? "unexpected error", 0);
            }
            run.Retries += read.Retries;
            reads.Add((source, board, read.Listed));
            found.AddRange(read.Listings);
            if (read.Complete)
            {
                run.SearchesSucceeded++;
                log.LogInformation("{Source}: {Count} UK adverts on {Employer}'s board", source.Source, read.Listings.Count, board.Employer);
            }
            else
            {
                run.SearchesFailed++;
                problems.Add($"{source.Source} board '{board.Board}': {read.Error}");
                log.LogWarning("{Source}: board {Board} failed ({Reason})", source.Source, board.Board, read.Error);
            }
        }
        return found;
    }

    /// <summary>One search. Board clients report failures in their result; anything one throws instead still costs only that search.</summary>
    private async Task<SearchResult> SearchOnceAsync(IJobSource source, string query, CancellationToken ct)
    {
        try
        {
            return await source.SearchAsync(query, options.Value.Location, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogError(ex, "{Source}: search '{Query}' threw", source.Source, query);
            return new([], 0, JobBoardPage.Reason(ex) ?? "unexpected error");
        }
    }

    /// <summary>The problems as one line for the run record, cut at <see cref="MaxErrorLength"/> with a count of the rest.</summary>
    internal static string? Summary(IReadOnlyList<string> problems)
    {
        if (problems.Count == 0) return null;
        var text = "";
        for (var i = 0; i < problems.Count; i++)
        {
            var next = text.Length == 0 ? problems[i] : $"{text}; {problems[i]}";
            var more = problems.Count - i - 1;
            if (next.Length + (more > 0 ? 16 : 0) > MaxErrorLength && text.Length > 0)
                return $"{text} (+{problems.Count - i} more)";
            text = next;
        }
        return Truncate(text);
    }

    private static string Truncate(string text) => text.Length <= MaxErrorLength ? text : text[..(MaxErrorLength - 1)] + "…";
}
