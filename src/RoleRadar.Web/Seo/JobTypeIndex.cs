using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Web;

/// <summary>
/// Which /jobs/{type} pages are offered to search engines (round 4, PR 07a), by <see cref="JobPages.IsIndexed"/> over the
/// stored day rows. With the database unreadable, or no history yet, today's live counts decide, without settling.
/// </summary>
public sealed class JobTypeIndex(MarketHistoryService history, MarketSnapshotService snapshots)
{
    public async Task<IReadOnlySet<string>> IndexedAsync(CancellationToken ct = default)
    {
        var read = await history.TryGetEveryCategoryAsync(JobPages.HistoryDays, ct);
        if (read.Available && read.Value.Count > 0) return JobPages.IndexedTypes(read.Value);
        var snapshot = await snapshots.GetAsync(ct);
        return Categories.All.Where(c => snapshot.LiveRolesIn(c.Key).Count() >= JobPages.MinimumRoles)
            .Select(c => c.Key).ToHashSet(StringComparer.Ordinal);
    }
}
