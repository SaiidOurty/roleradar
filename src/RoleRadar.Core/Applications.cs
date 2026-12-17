namespace RoleRadar.Core;

/// <summary>
/// A role the user marked as applied. Kept only in their own browser, never on the server.
/// <paramref name="Adverts"/> holds the source keys of every advert the role had when they applied,
/// so adverts that join it later can be told apart. <paramref name="FollowUpOn"/> is the day to chase it, if any.
/// </summary>
public sealed record AppliedRole(string Key, string Title, IReadOnlyList<string> Adverts, string? Via, DateTimeOffset AppliedAt,
    DateOnly? FollowUpOn = null);

/// <summary>An application matched to a role, with the adverts for that role that appeared after it.</summary>
public sealed record AppliedMatch(AppliedRole Applied, IReadOnlyList<JobListing> NewAdverts)
{
    /// <summary>Advertisers behind the new adverts, one name each.</summary>
    public IReadOnlyList<string> NewAdvertisers =>
        NewAdverts.Where(l => l.Company.Length > 0).DistinctBy(l => Text.PosterKey(l.Company)).Select(l => l.Company).ToList();
}

/// <summary>The result of importing applications: the combined list and how many were new or changed.</summary>
public sealed record AppliedMerge(IReadOnlyList<AppliedRole> Applications, int Added, int Updated);

public static class Applications
{
/// <summary>Days after applying that a follow-up is first suggested; the visitor can change or clear it.</summary>
    public const int FollowUpAfterDays = 7;

    /// <summary>
    /// Recording an application: the role's key and title, every advert it has now, who it went through, and a
    /// reminder to follow up a week later.
    /// </summary>
    public static AppliedRole Record(RoleCluster role, string? via, DateTimeOffset at) =>
        new(role.Key, role.Title, AdvertKeys(role), string.IsNullOrWhiteSpace(via) ? null : via.Trim(), at,
            DateOnly.FromDateTime(at.UtcDateTime).AddDays(FollowUpAfterDays));

    /// <summary>The application with a new follow-up day, or none.</summary>
    public static AppliedRole FollowUp(AppliedRole applied, DateOnly? on) => applied with { FollowUpOn = on };

    /// <summary>The follow-up day has come.</summary>
    public static bool FollowUpDue(AppliedRole applied, DateOnly today) => applied.FollowUpOn is { } on && on <= today;

    /// <summary>
    /// The application for this role, if there is one: same role key, or failing that any advert in common.
    /// Matching on adverts keeps an application attached when a role's key changes, which happens if an
    /// older advert for the same job is found later and becomes the role's first.
    /// </summary>
    public static AppliedMatch? Match(RoleCluster role, IReadOnlyList<AppliedRole> applied)
    {
        if (applied.Count == 0) return null;
        var adverts = AdvertKeys(role).ToHashSet(StringComparer.Ordinal);
        var match = applied.FirstOrDefault(a => a.Key == role.Key) ?? applied.FirstOrDefault(a => a.Adverts.Any(adverts.Contains));
        if (match is null) return null;
        var known = match.Adverts.ToHashSet(StringComparer.Ordinal);
        var fresh = role.Listings.DistinctBy(l => l.SourceKey).Where(l => !known.Contains(l.SourceKey))
            .OrderBy(l => l.AdvertisedFrom).ToList();
        return new AppliedMatch(match, fresh);
    }

    /// <summary>
    /// The tracked role an application is for: its key; failing that the role holding the advert the key names (the
    /// role's first when applying, so after a role splits this is the part it started from); failing that the role
    /// sharing the most adverts it was made through. Null when the role is no longer tracked.
    /// </summary>
    public static RoleView? FindRole(IReadOnlyList<RoleView> roles, AppliedRole applied) =>
        roles.FirstOrDefault(r => r.Cluster.Key == applied.Key)
        ?? roles.FirstOrDefault(r => r.Cluster.Holds(applied.Key))
        ?? roles.Select(r => (Role: r, Shared: r.Cluster.Listings.Count(l => applied.Adverts.Contains(l.SourceKey))))
            .Where(x => x.Shared > 0).OrderByDescending(x => x.Shared).Select(x => x.Role).FirstOrDefault();

    /// <summary>The application with the role's current adverts marked as seen, so the "new adverts" warning clears.</summary>
    public static AppliedRole Acknowledge(AppliedRole applied, RoleCluster role) =>
        applied with { Adverts = applied.Adverts.Union(AdvertKeys(role), StringComparer.Ordinal).ToList() };

    /// <summary>
    /// Adds imported applications to the ones already saved, so importing never loses anything. The same role in both
    /// is one application: every advert either knew of, the earlier date, and the note already saved here if it has one.
    /// </summary>
    public static AppliedMerge Merge(IReadOnlyList<AppliedRole> saved, IReadOnlyList<AppliedRole> imported)
    {
        var merged = saved.ToList();
        int added = 0, updated = 0;
        foreach (var incoming in imported)
        {
            var i = merged.FindIndex(a => a.Key == incoming.Key);
            if (i < 0)
            {
                merged.Add(incoming);
                added++;
                continue;
            }
            var current = merged[i];
            var combined = current with
            {
                Adverts = current.Adverts.Union(incoming.Adverts, StringComparer.Ordinal).ToList(),
                Via = current.Via ?? incoming.Via,
                FollowUpOn = current.FollowUpOn ?? incoming.FollowUpOn,
                AppliedAt = current.AppliedAt <= incoming.AppliedAt ? current.AppliedAt : incoming.AppliedAt,
            };
            if (combined.Adverts.Count != current.Adverts.Count || combined.Via != current.Via || combined.FollowUpOn != current.FollowUpOn || combined.AppliedAt != current.AppliedAt)
            {
                merged[i] = combined;
                updated++;
            }
        }
        return new AppliedMerge(merged, added, updated);
    }

    private static List<string> AdvertKeys(RoleCluster role) => role.Listings.Select(l => l.SourceKey).Distinct(StringComparer.Ordinal).ToList();
}
