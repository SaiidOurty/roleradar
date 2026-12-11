using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace RoleRadar.Infrastructure.Ingestion;

public sealed record UpsertResult(int Added, int Updated);

/// <summary>
/// Stores what each poll sees. Job boards don't give a reliable history, so we
/// build our own: first-seen, last-seen and how many polls a listing appeared in.
/// </summary>
public sealed class ListingStore(RoleRadarDbContext db)
{
    public async Task<UpsertResult> UpsertAsync(IEnumerable<JobListing> fetched, DateTimeOffset now, CancellationToken ct = default)
    {
        var incoming = fetched
            .Where(l => !string.IsNullOrWhiteSpace(l.ExternalId))
            .DistinctBy(l => (l.Source, l.ExternalId))
            .ToList();
        if (incoming.Count == 0) return new(0, 0);

        var sources = incoming.Select(l => l.Source).Distinct().ToList();
        var ids = incoming.Select(l => l.ExternalId).ToList();
        var existing = await db.Listings
            .Where(l => sources.Contains(l.Source) && ids.Contains(l.ExternalId))
            .ToDictionaryAsync(l => (l.Source, l.ExternalId), ct);

        int added = 0, updated = 0;
        foreach (var l in incoming)
        {
            if (existing.TryGetValue((l.Source, l.ExternalId), out var current))
            {
                current.LastSeenAt = now;
                current.TimesSeen++;
                current.Title = l.Title;
                current.Location = l.Location;
                current.SalaryMin = l.SalaryMin;
                current.SalaryMax = l.SalaryMax;
                current.SalaryIsPredicted = l.SalaryIsPredicted;
                current.ExpiresAt = l.ExpiresAt ?? current.ExpiresAt;
                if (l.PosterType != PosterType.Unknown) current.PosterType = l.PosterType;
                current.SearchCategory ??= l.SearchCategory;
                updated++;
            }
            else
            {
                l.Id = 0;
                l.FirstSeenAt = now;
                l.LastSeenAt = now;
                l.TimesSeen = 1;
                db.Listings.Add(l);
                added++;
            }
        }

        await db.SaveChangesAsync(ct);
        return new(added, updated);
    }

    /// <summary>
    /// Deletes job-board listings not seen since <paramref name="cutoff"/>: they are outside the
    /// history window, so no analysis uses them. Demo data is left to the seeder.
    /// </summary>
    public async Task<int> PurgeNotSeenSinceAsync(DateTimeOffset cutoff, CancellationToken ct = default)
    {
        // Compared in memory: SQLite can't translate DateTimeOffset comparisons.
        var stale = (await db.Listings.AsNoTracking()
                .Where(l => l.Source != JobSource.Demo)
                .Select(l => new { l.Id, l.LastSeenAt })
                .ToListAsync(ct))
            .Where(l => l.LastSeenAt < cutoff)
            .Select(l => l.Id)
            .ToList();
        if (stale.Count == 0) return 0;

        var deleted = 0;
        foreach (var chunk in stale.Chunk(500))
            deleted += await db.Listings.Where(l => chunk.Contains(l.Id)).ExecuteDeleteAsync(ct);
        return deleted;
    }
}
