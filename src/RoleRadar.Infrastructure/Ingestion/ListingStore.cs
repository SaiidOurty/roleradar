using RoleRadar.Core;
using RoleRadar.Infrastructure.Data;
using RoleRadar.Infrastructure.Sources;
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
            FitToColumns(l);
            if (existing.TryGetValue((l.Source, l.ExternalId), out var current))
            {
                // A closed advert the search still returns isn't "seen" again: last seen stays when it was last really up.
                if (current.ClosedAt is null) current.LastSeenAt = now;
                current.TimesSeen++;
                current.Title = l.Title;
                current.Location = l.Location;
                current.SalaryMin = l.SalaryMin;
                current.SalaryMax = l.SalaryMax;
                current.SalaryIsPredicted = l.SalaryIsPredicted;
                current.ExpiresAt = l.ExpiresAt ?? current.ExpiresAt;
                if (l.PosterType != PosterType.Unknown) current.PosterType = l.PosterType;
                current.SearchCategory ??= l.SearchCategory;
                // A source that reads each advert's text with the listing (an employer's board) keeps what it read current.
                if (l.DetailsReadAt is not null)
                {
                    current.Company = l.Company;
                    current.Description = l.Description;
                    current.Url = l.Url;
                    current.DetailsReadAt = l.DetailsReadAt;
                    current.TextSignals = l.TextSignals;
                    current.SkillNeeds = l.SkillNeeds;
                    current.Fingerprint = l.Fingerprint;
                }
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
    /// Closes or reopens one employer board's stored adverts after a read of it (round 4, PR 16; see
    /// <see cref="EmployerBoards.Reconcile"/>). <paramref name="listed"/> is null when the read failed. Returns how many it closed.
    /// </summary>
    public async Task<int> ReconcileBoardAsync(JobSource source, string board, IReadOnlySet<string>? listed, DateTimeOffset now, CancellationToken ct = default)
    {
        var prefix = board + ":";
        var stored = await db.Listings.Where(l => l.Source == source && l.ExternalId.StartsWith(prefix)).ToListAsync(ct);
        var closed = EmployerBoards.Reconcile(stored, listed, now);
        await db.SaveChangesAsync(ct);
        return closed;
    }

    /// <summary>
    /// Cuts a job board's free text to the columns' lengths (the model's, so they're stated once). PostgreSQL refuses an
    /// overlong value, and one refused advert would fail the save of every advert in the run.
    /// </summary>
    private void FitToColumns(JobListing l)
    {
        l.Title = SourceText.Fit(l.Title, Limit(nameof(JobListing.Title)));
        l.Company = SourceText.Fit(l.Company, Limit(nameof(JobListing.Company)));
        l.Location = SourceText.Fit(l.Location, Limit(nameof(JobListing.Location)));
    }

    private int Limit(string property) =>
        db.Model.FindEntityType(typeof(JobListing))!.FindProperty(property)!.GetMaxLength()
        ?? throw new InvalidOperationException($"{nameof(JobListing)}.{property} has no length limit to fit.");

    /// <summary>
    /// Deletes job-board listings not seen since <paramref name="cutoff"/>: they are outside the
    /// history window, so no analysis uses them. Demo data is left to the seeder.
    /// </summary>
    public async Task<int> PurgeNotSeenSinceAsync(DateTimeOffset cutoff, CancellationToken ct = default)
    {
        return await db.Listings.Where(l => l.Source != JobSource.Demo && l.LastSeenAt < cutoff).ExecuteDeleteAsync(ct);
    }
}
