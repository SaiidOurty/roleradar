using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace RoleRadar.Infrastructure.Places;

/// <summary>A place name's stored location: coordinates, or the reason it has none, and the rules version that decided it.</summary>
public sealed class PlaceLocationRecord
{
    /// <summary>The Key column's length. A name's key can be longer than the name ("&amp;" becomes " and ").</summary>
    public const int MaxKeyLength = 200;

    /// <summary>The name in one form (<see cref="PlaceLocator.Key"/>), so "St. Albans" and "St Albans" share a row.</summary>
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public PlaceOutcome Outcome { get; set; }

    /// <summary>For a town matched by name: how many other places share that name (see <see cref="PlaceMatch.SharesNameWith"/>).</summary>
    public int SharesNameWith { get; set; }

    /// <summary>The <see cref="PlaceReferenceData.Version"/> the result was decided under.</summary>
    public string Version { get; set; } = "";
    public DateTimeOffset CheckedAt { get; set; }

    public PlaceMatch Match => new(Outcome, Latitude is { } lat && Longitude is { } lon ? new GeoPoint(lat, lon) : null) { SharesNameWith = SharesNameWith };
}

/// <summary>
/// Gives the place names in stored adverts coordinates, once each (see <see cref="PlaceLocator"/>). Located names are
/// only looked at again when the rules or reference files change; unlocated ones are retried weekly, since the place
/// data can change. Stored coordinates are never replaced by an ambiguous, unfound or weaker result. A town chosen while
/// other places share its name is logged once, and counted in each poll's summary, until a correction row confirms it.
/// </summary>
public sealed class PlaceLocationService(
    RoleRadarDbContext db,
    PlaceSearchClient search,
    PlaceReferenceData reference,
    TimeProvider clock,
    ILogger<PlaceLocationService> log)
{
    public static readonly TimeSpan RetryUnlocatedAfter = TimeSpan.FromDays(7);

    /// <summary>Searches failing this many times in a row mean the service is down: stop and try the rest next poll.</summary>
    private const int StopAfterFailures = 3;

    /// <summary>Locates the place names that are due; returns how many names' coordinates changed.</summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var names = (await db.Listings.AsNoTracking().Select(l => l.Location).Distinct().ToListAsync(ct))
            .Select(UkPlace.Name).OfType<string>()
            .DistinctBy(PlaceLocator.Key).Where(n => PlaceLocator.Key(n).Length > 0)
            .ToList();
        // A key too long for its column would fail every save, and stop the names after it from ever being stored.
        var tooLong = names.Where(n => PlaceLocator.Key(n).Length > PlaceLocationRecord.MaxKeyLength).ToList();
        if (tooLong.Count > 0)
        {
            log.LogWarning("Skipped {Count} place names too long to store, such as {Example}", tooLong.Count, tooLong[0]);
            names = names.Except(tooLong).ToList();
        }
        var stored = await db.PlaceLocations.ToDictionaryAsync(p => p.Key, ct);
        var due = names.Where(n => IsDue(stored.GetValueOrDefault(PlaceLocator.Key(n)), now)).ToList();

        int changed = 0, done = 0, failuresInARow = 0;
        foreach (var name in due)
        {
            var correction = reference.CorrectionFor(name);
            var district = reference.DistrictFor(name);
            IReadOnlyList<PlaceCandidate> candidates = [];
            if (PlaceLocator.NeedsSearch(name, correction, district))
            {
                if (await search.SearchAsync(name, ct) is not { } found)
                {
                    if (++failuresInARow >= StopAfterFailures) break;   // the rest stay due for next poll
                    continue;
                }
                failuresInARow = 0;
                candidates = found;
            }

            var key = PlaceLocator.Key(name);
            var match = PlaceLocator.Locate(name, correction, district, candidates);
            var record = stored.GetValueOrDefault(key);
            var before = record?.Match;
            if (record is null)
            {
                record = new PlaceLocationRecord { Key = key, Name = name };
                db.PlaceLocations.Add(record);
                stored[key] = record;
            }
            if (match.Replaces(before))
            {
                if (match.Point != before?.Point) changed++;
                if (match.NeedsReview && before?.NeedsReview != true)
                    log.LogWarning("Place {Name}: chose the town, but {Others} other places share the name ({Alternatives}); confirm it, or name the right one, in the corrections file",
                        name, match.SharesNameWith, string.Join("; ", match.Alternatives));
                record.Name = name;
                record.Latitude = match.Point?.Latitude;
                record.Longitude = match.Point?.Longitude;
                record.Outcome = match.Outcome;
                record.SharesNameWith = match.SharesNameWith;
            }
            else
            {
                log.LogWarning("Place {Name}: kept its {Stored} coordinates rather than replace them with a {Outcome} result",
                    name, before!.Outcome, match.Outcome);
            }
            record.Version = reference.Version;
            record.CheckedAt = now;
            if (++done % 25 == 0) await db.SaveChangesAsync(ct);
        }
        await db.SaveChangesAsync(ct);
        LogCoverage(names, stored, done, due.Count - done);
        return changed;
    }

    private bool IsDue(PlaceLocationRecord? record, DateTimeOffset now) =>
        record is null
        || record.Version != reference.Version
        || (!record.Match.Located && record.CheckedAt <= now - RetryUnlocatedAfter);

    private void LogCoverage(IReadOnlyList<string> names, Dictionary<string, PlaceLocationRecord> stored, int checkedNow, int leftDue)
    {
        var results = names.Select(n => stored.GetValueOrDefault(PlaceLocator.Key(n))).OfType<PlaceLocationRecord>().ToList();
        var unlocated = results.Where(r => !r.Match.Located)
            .GroupBy(r => r.Outcome).OrderByDescending(g => g.Count())
            .Select(g => $"{g.Key} {g.Count()} ({string.Join(", ", g.Take(3).Select(r => r.Name))})");
        var toReview = results.Where(r => r.Match.NeedsReview).Select(r => r.Name).Order().ToList();
        log.LogInformation("Places: {Located} of {Names} place names located; checked {Checked}, {Left} left for next poll; unlocated: {Unlocated}; {ToReview} towns sharing their name to review: {Review}",
            results.Count(r => r.Match.Located), names.Count, checkedNow, leftDue,
            string.Join("; ", unlocated) is { Length: > 0 } u ? u : "none", toReview.Count, toReview.Count > 0 ? string.Join(", ", toReview) : "none");
    }
}
