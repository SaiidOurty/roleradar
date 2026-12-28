namespace RoleRadar.Core;

public sealed record SkillCount(string Skill, int Roles, double Share);

/// <summary>
/// What roles mentioning a skill pay compared with roles at the same level that don't mention it.
/// <paramref name="Roles"/> is how many salaried roles mention the skill and had a same-level comparison.
/// </summary>
public sealed record SkillPremium(string Skill, int Roles, decimal Median, decimal Premium);

/// <summary>Which skills the market asks for, and what they pay.</summary>
public static partial class Insights
{
    /// <summary>
    /// Skills the roles' full adverts name, essential or nice to have, counted once per role as a share of the roles whose
    /// adverts have been read for skills (round 4, PR 04). Titles and snippets said far too little: Python looked like 7%
    /// of roles when the adverts asked for it in 30%.
    /// </summary>
    public static IReadOnlyList<SkillCount> Skills(IReadOnlyList<RoleView> roles, IReadOnlyList<Skill> skills)
    {
        var read = ReadForSkills(roles);
        if (read.Count == 0) return [];
        return skills
            .Select(s => (Skill: s.Name, Roles: read.Count(r => r.Skills.Names(s.Name))))
            .Where(s => s.Roles > 0)
            .OrderByDescending(s => s.Roles).ThenBy(s => s.Skill)
            .Select(s => new SkillCount(s.Skill, s.Roles, (double)s.Roles / read.Count))
            .ToList();
    }

    /// <summary>How many of these roles have had their adverts read for skills: what <see cref="Skills"/> counts out of.</summary>
    public static int RolesReadForSkills(IReadOnlyList<RoleView> roles) => roles.Count(r => SkillNeeds.IsRead(r.Cluster));

    /// <summary>
    /// Skills found in each role's titles and snippets, counted once per role. Only the daily history uses this, so its
    /// series isn't broken by the switch to full adverts (round 4, PR 04); the page uses <see cref="Skills"/>.
    /// </summary>
    public static IReadOnlyList<SkillCount> SkillsInTitlesAndSnippets(IReadOnlyList<RoleView> roles, IReadOnlyList<Skill> skills)
    {
        if (roles.Count == 0) return [];
        return skills
            .Select(s => (Skill: s.Name, Roles: roles.Count(r => s.IsMentionedBy(r.Cluster))))
            .Where(s => s.Roles > 0)
            .OrderByDescending(s => s.Roles).ThenBy(s => s.Skill)
            .Select(s => new SkillCount(s.Skill, s.Roles, (double)s.Roles / roles.Count))
            .ToList();
    }

    /// <summary>The roles read for skills, each with the skills its adverts name.</summary>
    private static List<(RoleView Role, RoleSkills Skills)> ReadForSkills(IEnumerable<RoleView> roles) =>
        roles.Where(r => SkillNeeds.IsRead(r.Cluster)).Select(r => (r, SkillNeeds.For(r.Cluster))).ToList();

    /// <summary>
    /// Roles naming any skill of each area (round 3, PR 05): "any .NET skill" beside the one row per skill, so C# and
    /// Blazor aren't added up twice. Read from the full adverts, out of the roles read for skills, as <see cref="Skills"/>
    /// is (round 4, PR 04). Biggest first; areas no role names are left out.
    /// </summary>
    public static IReadOnlyList<SkillCount> SkillAreaTotals(IReadOnlyList<RoleView> roles)
    {
        var read = ReadForSkills(roles);
        if (read.Count == 0) return [];
        return SkillAreas.Totalled
            .Select(a => (a.Name, Roles: read.Count(r => a.Skills.Any(r.Skills.Names))))
            .Where(a => a.Roles > 0)
            .OrderByDescending(a => a.Roles).ThenBy(a => a.Name)
            .Select(a => new SkillCount(a.Name, a.Roles, (double)a.Roles / read.Count))
            .ToList();
    }

    /// <summary>
    /// The skills one role's adverts mention, most-mentioned first and then in the category's own order,
    /// so "Senior Software Engineer" can be shown as "C# · Azure · SQL Server".
    /// </summary>
    public static IReadOnlyList<string> StackOf(RoleCluster role, IReadOnlyList<Skill> skills, int max = 4) =>
        skills
            .Select((s, order) => (s.Name, Order: order, Adverts: s.AdvertsMentioning(role)))
            .Where(x => x.Adverts > 0)
            .OrderByDescending(x => x.Adverts).ThenBy(x => x.Order)
            .Take(max)
            .Select(x => x.Name)
            .ToList();

    /// <summary>
    /// Pay premium per skill. Each salaried role that mentions the skill is compared with the median pay of roles at the
    /// same seniority that don't, and the premium is the median of those gaps. Matching on level matters: skills that
    /// mostly appear in senior adverts would otherwise look better paid just because senior roles are.
    /// Both minimums are <see cref="Pay.MinimumSample"/> (#35): skills with fewer comparable roles are left out, and a
    /// level with fewer salaried roles without the skill can't be compared and is skipped. Only roles whose adverts have
    /// been read for skills take part, on both sides: an unread advert can't be said to lack a skill (round 4, PR 04).
    /// </summary>
    public static IReadOnlyList<SkillPremium> SkillPremiums(IReadOnlyList<RoleView> roles, IReadOnlyList<Skill> skills)
    {
        var paid = ReadForSkills(roles).Select(x => (x.Role, x.Skills, Mid: RoleMidpoint(x.Role))).Where(x => x.Mid is not null)
            .Select(x => (x.Role, x.Skills, Mid: x.Mid!.Value, Level: x.Role.Cluster.Seniority)).ToList();
        var result = new List<SkillPremium>();
        foreach (var skill in skills)
        {
            var mentions = paid.Select(x => x.Skills.Names(skill.Name)).ToList();
            var with = paid.Where((_, i) => mentions[i]).ToList();
            if (with.Count < Pay.MinimumSample) continue;
            var baseline = paid.Where((_, i) => !mentions[i])
                .GroupBy(x => x.Level)
                .Where(g => g.Count() >= Pay.MinimumSample)
                .ToDictionary(g => g.Key, g => Pay.Median(g.Select(x => x.Mid))!.Value);
            var compared = with.Where(x => baseline.ContainsKey(x.Level)).ToList();
            if (compared.Count < Pay.MinimumSample) continue;
            result.Add(new SkillPremium(skill.Name, compared.Count,
                Pay.Round(Pay.Median(compared.Select(x => x.Mid))!.Value),
                Pay.Round(Pay.Median(compared.Select(x => x.Mid - baseline[x.Level]))!.Value)));
        }
        return result.OrderByDescending(p => p.Premium).ThenByDescending(p => p.Roles).ThenBy(p => p.Skill).ToList();
    }
}
