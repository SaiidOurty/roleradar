namespace RoleRadar.Core;

/// <summary>
/// A search the visitor saved in their browser: a name and the search's URL parameters
/// (<see cref="RoleQuery.ToQueryString"/>, with the category always stated), so it opens the roles page, the RSS feed or
/// the API alike. Kept only in the browser; Role Radar never stores it.
/// </summary>
/// <param name="CreatedAt">When it was saved: before its first visit, roles are new if first seen after this.</param>
/// <param name="LastOpenedAt">When the roles page last showed it; null until then.</param>
/// <param name="NewSince">The cutoff for "new" marks during the current visit (see <see cref="Open"/>).</param>
public sealed record SavedSearch(string Id, string Name, string Query, DateTimeOffset CreatedAt,
    DateTimeOffset? LastOpenedAt = null, DateTimeOffset? NewSince = null)
{
    /// <summary>Opening a search again within this long continues the same visit, so its "new" marks stay.</summary>
    public static readonly TimeSpan VisitGap = TimeSpan.FromHours(1);

    /// <summary>
    /// The search opened at <paramref name="now"/>. A new visit starts on the first open, or when it was last opened
    /// more than <see cref="VisitGap"/> ago: its roles are then new if first seen after that last open. Inside a visit
    /// the cutoff stays.
    /// </summary>
    public SavedSearch Open(DateTimeOffset now) => this with
    {
        NewSince = LastOpenedAt is not { } last ? CreatedAt
            : now - last > VisitGap ? last
            : NewSince ?? last,
        LastOpenedAt = now,
    };

    /// <summary>Away from the search (its page, the nav), roles first seen after this are new to the visitor.</summary>
    public DateTimeOffset UnseenSince => LastOpenedAt ?? CreatedAt;

    /// <summary>
    /// A role is new when Role Radar first saw any of its adverts after <paramref name="since"/>. A repost joins a role
    /// already seen, so it isn't new; an advert the board dates earlier but that only just arrived is.
    /// </summary>
    public static bool IsNew(RoleCluster role, DateTimeOffset since) => role.FirstSeenAt > since;
}
