using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Web;

/// <summary>
/// Which /jobs/in/{town} pages are offered to search engines (round 4, PR 07b), by <see cref="JobPages.IndexedTowns"/>
/// over the stored town rows. Towns start out of the index, so with no history, or the database unreadable, none is.
/// </summary>
public sealed class JobTownIndex(TownHistoryService history)
{
    public async Task<IReadOnlySet<string>> IndexedAsync(CancellationToken ct = default) =>
        JobPages.IndexedTowns((await history.TryGetAsync(JobPages.HistoryDays, ct)).Value);
}
