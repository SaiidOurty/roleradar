namespace RoleRadar.Core;

/// <summary>
/// Where links to adverts left out of the analysis should go (#112). A role's key is one of its adverts' ids, and links
/// (bookmarks, RSS items, old pages) use it. When that advert is later left out (it's abroad, #83, or its job board was
/// switched off), no role holds the key, though the role's other adverts are still live under another key. Each left-out
/// advert maps to the role holding the most of its former clustermates: the same advertiser's adverts with the same title.
/// Clustering again with every advert would also find them, but doubles the work and could join roles kept apart.
/// </summary>
public static class FormerRoles
{
    /// <summary>Left-out advert key (<see cref="RoleCluster.KeyOf"/>) → the key of the role it now points to.</summary>
    public static IReadOnlyDictionary<string, string> Map(IEnumerable<JobListing> excluded, IReadOnlyList<RoleView> roles)
    {
        var byKey = new Dictionary<string, List<(RoleView Role, int Shared)>>(StringComparer.Ordinal);
        foreach (var role in roles)
            foreach (var group in role.Cluster.Listings.GroupBy(MateKey))
            {
                if (!byKey.TryGetValue(group.Key, out var list)) byKey[group.Key] = list = [];
                list.Add((role, group.Count()));
            }

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var advert in excluded)
            if (byKey.TryGetValue(MateKey(advert), out var candidates))
                map[RoleCluster.KeyOf(advert)] = candidates.OrderByDescending(c => c.Shared).First().Role.Cluster.Key;
        return map;
    }

    private static string MateKey(JobListing l) =>
        $"{Text.PosterKey(l.Company)}|{string.Join(' ', Text.TitleTokens(l.Title).Order(StringComparer.Ordinal))}";
}
