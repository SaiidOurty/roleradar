namespace RoleRadar.Core;

/// <summary>One entry on the role list: a role, and the same advert's copies in other places shown under it (#166).</summary>
public sealed record ListEntry(RoleView Lead, IReadOnlyList<RoleView> Copies)
{
    /// <summary>How many roles the entry stands for.</summary>
    public int Roles => 1 + Copies.Count;
}

/// <summary>
/// Groups one advertiser's same job title posted in several places within <see cref="Window"/>: agencies post one
/// vacancy to many towns (Noir's ".NET Developer" went to 45 places on 30 Nov 2026 and more over the next two weeks),
/// and the clusterer rightly keeps different towns apart. A trailing place in the title (".NET Developer - Colchester")
/// is ignored (round 3, PR 03). The roles aren't merged: each keeps its page, score, pay and place in searches, so a wrong
/// grouping costs a click, never data. A role joins a group only within the window of the group's first role, so groups
/// can't chain across months. Used by the role list and by the Insights counts.
/// </summary>
public static class AdvertCopies
{
    /// <summary>How far apart a copy's first advert date can be from its group's first role.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(14);

    /// <summary>
    /// Entries in the order given: a group sits where its first role was, led by it. A role in a place its group already
    /// has stays its own entry (two roles kept apart in one town are different jobs).
    /// </summary>
    public static IReadOnlyList<ListEntry> Collapse(IReadOnlyList<RoleView> roles)
    {
        var entries = new List<(RoleView Lead, List<RoleView> Copies, HashSet<string> Places)>();
        var byKey = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var role in roles)
        {
            var place = Place(role);
            var key = Key(role);
            if (key is not null && byKey.TryGetValue(key, out var groups) &&
                groups.FirstOrDefault(g => Near(entries[g].Lead, role) && !entries[g].Places.Contains(place), -1) is var at && at >= 0)
            {
                entries[at].Places.Add(place);
                entries[at].Copies.Add(role);
                continue;
            }
            if (key is not null)
            {
                if (!byKey.TryGetValue(key, out var list)) byKey[key] = list = [];
                list.Add(entries.Count);
            }
            entries.Add((role, [], new HashSet<string>(StringComparer.OrdinalIgnoreCase) { place }));
        }
        return entries.Select(e => new ListEntry(e.Lead, e.Copies)).ToList();
    }

    private static bool Near(RoleView lead, RoleView role) =>
        (lead.Cluster.FirstAdvertisedAt - role.Cluster.FirstAdvertisedAt).Duration() <= Window;

    private static string? Key(RoleView role)
    {
        var advert = role.Cluster.Representative;
        var advertiser = Text.PosterKey(advert.Company);
        if (string.IsNullOrWhiteSpace(advertiser)) return null;
        var title = string.Join(' ', Text.TitleTokens(UkPlace.TitleWithoutPlace(advert.Title, advert.Location)).Order(StringComparer.Ordinal));
        return $"{advertiser}|{title}";
    }

    private static string Place(RoleView role) => role.Cluster.Location.Trim();
}
