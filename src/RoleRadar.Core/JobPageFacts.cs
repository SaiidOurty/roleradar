namespace RoleRadar.Core;

/// <summary>
/// What a /jobs page (a job type, round 4, PR 07a, or a town, PR 07b) shows, all from its live roles: how many adverts
/// were merged into them, the share hiding pay and the share re-posted, counted per role; the median advertised pay with
/// its sample (null below <see cref="Pay.MinimumSample"/>); the skills the full adverts ask for; and the best-signal roles.
/// </summary>
public sealed record JobPageFacts(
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

    /// <param name="skills">The skills to count: a job type's own, or every skill for a town.</param>
    public static JobPageFacts Of(IReadOnlyList<RoleView> live, IReadOnlyList<Skill> skills, DateTimeOffset dataAt) => new(
        live.Count,
        live.Sum(r => r.Cluster.Listings.Count),
        Insights.Share(live, r => r.Cluster.DisclosedSalary is null),
        Insights.Share(live, r => r.Cluster.RepostCount > 0),
        Insights.AnnualPay(live),
        Insights.Skills(live, skills).Take(SkillsShown).ToList(),
        Insights.RolesReadForSkills(live),
        live.OrderByDescending(r => r.Signal.Score).ThenByDescending(r => r.Cluster.LastSeenAt).Take(RolesShown).ToList(),
        dataAt);

    /// <summary>A job type's facts, from its live roles.</summary>
    public static JobPageFacts ForType(MarketSnapshot snapshot, JobCategory category) =>
        Of(snapshot.LiveRolesIn(category.Key).ToList(), category.Skills, snapshot.GeneratedAt);
}
