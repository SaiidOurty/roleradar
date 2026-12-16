using Microsoft.AspNetCore.WebUtilities;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Ingestion;
using RoleRadar.Infrastructure.Places;

namespace RoleRadar.Web;

/// <summary>
/// The live roles a saved search finds now, and how many are new to the visitor (see <see cref="SavedSearch"/>).
/// Its place is looked up like any other (cached); while the lookup is busy or down its count is unknown rather than
/// guessed. Values the search no longer understands are left out, as the roles page does.
/// </summary>
public sealed class SavedSearchRoles(MarketSnapshotService snapshots, VisitorLocationService places)
{
    /// <summary>New roles per search id, since each was last opened; null when it can't be counted right now.</summary>
    public async Task<IReadOnlyDictionary<string, int?>> CountNewAsync(IReadOnlyList<SavedSearch> searches, CancellationToken ct = default)
    {
        var counts = new Dictionary<string, int?>();
        foreach (var (search, roles) in await NewRolesAsync(searches, ct)) counts[search.Id] = roles?.Count;
        return counts;
    }

    /// <summary>Roles new to any of the searches, each counted once: the nav's "N new".</summary>
    public async Task<int> NewRoleCountAsync(IReadOnlyList<SavedSearch> searches, CancellationToken ct = default) =>
        (await NewRolesAsync(searches, ct)).SelectMany(x => x.Roles ?? []).Select(r => r.Cluster.Key).Distinct().Count();

    private async Task<List<(SavedSearch Search, List<RoleView>? Roles)>> NewRolesAsync(IReadOnlyList<SavedSearch> searches, CancellationToken ct)
    {
        var result = new List<(SavedSearch, List<RoleView>?)>();
        if (searches.Count == 0) return result;
        var snapshot = await snapshots.GetAsync(ct);
        var live = snapshot.Roles.Where(r => snapshot.IsLive(r.Cluster)).ToList();
        foreach (var search in searches)
        {
            var query = await QueryAsync(search.Query, ct);
            result.Add((search, query?.Apply(live, snapshot.PointOf).Where(r => SavedSearch.IsNew(r.Cluster, search.UnseenSince)).ToList()));
        }
        return result;
    }

    /// <summary>The search with its place looked up; null when the place can't be settled right now.</summary>
    private async Task<RoleQuery?> QueryAsync(string text, CancellationToken ct)
    {
        var values = QueryHelpers.ParseQuery(text);
        var read = RoleQueryLink.Read(name => values.TryGetValue(name, out var v) ? v.ToString() : null);
        if (read.Near is null) return read.Query;
        var lookup = await places.ResolveAsync(read.Near, ct);
        return lookup.Location is { } location ? read.Query with { Near = location } : null;
    }
}
