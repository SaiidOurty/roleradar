using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;

namespace RoleRadar.Web;

/// <summary>
/// Which /jobs/in/{town} pages (round 4, PR 07b) and /jobs/{type}/in/{town} pages (PR 07c) are offered to search engines, by <see cref="JobPages.IndexedTowns"/>
/// over the stored town rows. Towns start out of the index, so with no history, or the database unreadable, none is.
/// </summary>
public sealed class JobTownIndex(TownHistoryService history)
{
    public async Task<IReadOnlySet<string>> IndexedAsync(CancellationToken ct = default) =>
        JobPages.IndexedTowns((await history.TryGetAsync(JobPages.HistoryDays, ct)).Value);

    /// <summary>The indexed /jobs/{type}/in/{town} pages (round 4, PR 07c), as <see cref="JobPages.TypeTownKey"/> keys.</summary>
    public async Task<IReadOnlySet<string>> IndexedTypeTownsAsync(CancellationToken ct = default) =>
        JobPages.IndexedTypeTowns((await history.TryGetTypeTownsAsync(JobPages.HistoryDays, ct)).Value);
}
