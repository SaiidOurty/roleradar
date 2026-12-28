namespace RoleRadar.Core;

/// <summary>
/// What a /jobs/{type} page shows about its job type (round 4, PR 07a), all from the type's live roles: how many adverts
/// were merged into them, the share hiding pay and the share re-posted, counted per role; the median advertised pay with
/// its sample (null below <see cref="Pay.MinimumSample"/>); the skills the full adverts ask for; and the best-signal roles.
/// </summary>
public sealed record JobTypeFacts(
    JobCategory Category,
    int Roles,
    int Adverts,
    double HiddenPayShare,
    double RepostedShare,
    PaySummary Pay,
    IReadOnlyList<SkillCount> TopSkills,
    int RolesReadForSkills,
    IReadOnlyList<RoleView> BestRoles,
    DateTimeOffset DataAt)
{
    public const int SkillsShown = 8;
    public const int RolesShown = 20;

    public static JobTypeFacts Of(MarketSnapshot snapshot, JobCategory category)
    {
        var live = snapshot.LiveRolesIn(category.Key).ToList();
        return new JobTypeFacts(
            category,
            live.Count,
            live.Sum(r => r.Cluster.Listings.Count),
            Insights.Share(live, r => r.Cluster.DisclosedSalary is null),
            Insights.Share(live, r => r.Cluster.RepostCount > 0),
            Insights.AnnualPay(live),
            Insights.Skills(live, category.Skills).Take(SkillsShown).ToList(),
            Insights.RolesReadForSkills(live),
            live.OrderByDescending(r => r.Signal.Score).ThenByDescending(r => r.Cluster.LastSeenAt).Take(RolesShown).ToList(),
            snapshot.GeneratedAt);
    }
}
