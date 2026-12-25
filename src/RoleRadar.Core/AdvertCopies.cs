namespace RoleRadar.Core;

/// <summary>One entry on the role list: a role, and the same advert's copies in other places shown under it (#166).</summary>
public sealed record ListEntry(RoleView Lead, IReadOnlyList<RoleView> Copies)
{
    /// <summary>How many roles the entry stands for.</summary>
    public int Roles => 1 + Copies.Count;
}

/// <summary>
/// Groups, for the role list only, one advertiser's same job title posted in several places on the same day: agencies
/// post one vacancy to many towns at once (Noir's ".NET Developer" went to 45 places on 30 Nov 2026), and the clusterer
/// rightly keeps different towns apart. The roles aren't merged: each keeps its page, score, pay and place in searches,
/// so a wrong grouping costs a click, never data. The key is exact (advertiser, title words, day), so groups can't chain.
/// </summary>
public static class AdvertCopies
{
    /// <summary>
    /// Entries in the order given: a group sits where its first role was, led by it. A role in a place its group already
    /// has stays its own entry (two roles kept apart in one town are different jobs).
    /// </summary>
    public static IReadOnlyList<ListEntry> Collapse(IReadOnlyList<RoleView> roles)
    {
        var entries = new List<(RoleView Lead, List<RoleView> Copies, HashSet<string> Places)>();
        var byKey = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var role in roles)
        {
            var place = Place(role);
            if (Key(role) is { } key && byKey.TryGetValue(key, out var at) && entries[at].Places.Add(place))
            {
                entries[at].Copies.Add(role);
                continue;
            }
            if (Key(role) is { } newKey) byKey.TryAdd(newKey, entries.Count);
            entries.Add((role, [], new HashSet<string>(StringComparer.OrdinalIgnoreCase) { place }));
        }
        return entries.Select(e => new ListEntry(e.Lead, e.Copies)).ToList();
    }

    private static string? Key(RoleView role)
    {
        var advert = role.Cluster.Representative;
        var advertiser = Text.PosterKey(advert.Company);
        if (string.IsNullOrWhiteSpace(advertiser)) return null;
        var title = string.Join(' ', Text.TitleTokens(advert.Title).Order(StringComparer.Ordinal));
        return $"{advertiser}|{title}|{role.Cluster.FirstAdvertisedAt.UtcDateTime:yyyy-MM-dd}";
    }

    private static string Place(RoleView role) => role.Cluster.Location.Trim();
}
