using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class InsightsTests
{
    [Fact]
    public void Advertiser_report_counts_roles_reposts_shared_roles_and_hidden_salaries()
    {
        var roles = new[]
        {
            // Reposted by Acme after 20 days, also advertised by Bluefin.
            Role(Listing(company: "Acme Recruitment", firstSeenDaysAgo: 30),
                 Listing(company: "Acme Recruitment", firstSeenDaysAgo: 10),
                 Listing(company: "Bluefin Recruitment", firstSeenDaysAgo: 9)),
            Role(Listing(title: "Junior C# Developer", company: "Acme Recruitment Ltd", min: null, max: null)),
        };

        var acme = Insights.Advertisers(roles).Single(a => a.Key == Text.PosterKey("Acme Recruitment"));

        Assert.Equal(3, acme.Adverts);
        Assert.Equal(2, acme.Roles);
        Assert.Equal(1, acme.RepostedRoles);
        Assert.Equal(1, acme.SharedRoles);
        Assert.Equal(1 / 3.0, acme.HiddenSalaryShare, 3);
        Assert.Equal(0.5, acme.RepostRate);
    }

    [Fact]
    public void Skills_are_counted_once_per_role_from_titles_and_snippets()
    {
        var roles = new[]
        {
            Role(Listing(description: "Azure and Azure DevOps, SQL Server."), Listing(description: "Lots of Azure.")),
            Role(Listing(title: "Blazor Developer", description: "React and TypeScript front end.")),
            Role(Listing(description: "Nothing relevant here at all.")),
        };

        var skills = Insights.SkillsInTitlesAndSnippets(roles, Categories.Find(Categories.DotNetKey)!.Skills).ToDictionary(s => s.Skill);

        Assert.Equal(1, skills["Azure"].Roles);
        Assert.Equal(1 / 3.0, skills["Azure"].Share, 3);
        Assert.Equal(1, skills["Blazor"].Roles);
        Assert.Equal(1, skills["React"].Roles);
        Assert.False(skills.ContainsKey("Kubernetes"));
    }

    [Fact]
    public void Salary_by_seniority_uses_one_midpoint_per_role_and_skips_day_rates()
    {
        var roles = new[]
        {
            Role(Listing(title: "Senior .NET Developer", min: 60_000, max: 70_000), Listing(title: "Senior .NET Developer", min: 60_000, max: 70_000)),
            Role(Listing(title: "Senior C# Developer", min: 80_000, max: 90_000)),
            Role(Listing(title: "Senior C# Contractor", min: 500, max: 600)),
            Role(Listing(title: "Junior .NET Developer", min: 30_000, max: 30_000)),
        };

        var buckets = Insights.SalaryBySeniority(roles);

        Assert.Equal(["Junior", "Senior"], buckets.Select(b => b.Label));
        var senior = buckets.Single(b => b.Label == "Senior");
        Assert.Equal(2, senior.Roles);      // two adverts of one role count once; the day rate not at all
        Assert.Null(senior.Median);         // below Pay.MinimumSample: the row stays, without figures (#35)
    }

    [Fact]
    public void Salary_by_region_gives_a_region_its_figures_only_with_enough_roles()   // was by town, before F5 PR 4
    {
        var roles = Enumerable.Range(0, Pay.MinimumSample).Select(i => Role(Listing(location: "Leeds", min: 50_000 + i * 1000, max: 50_000 + i * 1000)))
            .Append(Role(Listing(location: "Cardiff"))).ToList();

        var regions = Insights.SalaryByRegion(roles, place => place == "Leeds" ? "Yorkshire and The Humber" : "Wales");

        Assert.Equal([("Yorkshire and The Humber", true), ("Wales", false)], regions.Select(r => (r.Label, r.Median is not null)));
    }

    [Fact]
    public void Timeline_shows_first_advert_other_advertisers_reposts_and_last_seen()
    {
        var cluster = new RoleCluster
        {
            Key = "k",
            Listings =
            [
                Listing(company: "Acme Recruitment", firstSeenDaysAgo: 30),
                Listing(company: "Bluefin Recruitment", firstSeenDaysAgo: 28),
                Listing(company: "Acme Recruitment", firstSeenDaysAgo: 29), // same week: duplicate, not a repost
                Listing(company: "Acme Recruitment", firstSeenDaysAgo: 5),
            ],
        };

        var kinds = Insights.Timeline(cluster).Select(e => e.Kind).ToList();

        Assert.Equal(
            [TimelineEventKind.FirstAdvert, TimelineEventKind.NewAdvertiser, TimelineEventKind.Repost, TimelineEventKind.LastSeen],
            kinds);
        // Measured from Acme's latest earlier post (29 days ago), not its first.
        Assert.Contains("24 days", Insights.Timeline(cluster)[2].Detail);
    }

    private static readonly Skill AzureSkill = new("Azure", new System.Text.RegularExpressions.Regex(@"\bazure\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase));

    [Fact]
    public void Skill_premium_compares_each_role_with_same_level_roles_without_the_skill()
    {
        var roles = new List<RoleView>();
        // Senior roles without Azure pay 60k, senior Azure roles 70k: a 10k premium.
        for (var i = 0; i < 10; i++) roles.Add(Role(Listing(title: "Senior Developer", description: "C# and SQL.", min: 60_000, max: 60_000).Read()));
        for (var i = 0; i < 5; i++) roles.Add(Role(Listing(title: "Senior Developer", description: "C# on Azure.", min: 70_000, max: 70_000).Read()));
        // Junior roles without Azure pay 30k, junior Azure roles 32k: a 2k premium.
        for (var i = 0; i < 10; i++) roles.Add(Role(Listing(title: "Junior Developer", description: "C# and SQL.", min: 30_000, max: 30_000).Read()));
        for (var i = 0; i < 5; i++) roles.Add(Role(Listing(title: "Junior Developer", description: "C# on Azure.", min: 32_000, max: 32_000).Read()));

        var azure = Assert.Single(Insights.SkillPremiums(roles, [AzureSkill]));

        // A raw comparison would say Azure pays more simply because half the Azure roles are senior; matched by level
        // the gaps are 10k and 2k, whose median (10 values: five of each) is 6k.
        Assert.Equal(10, azure.Roles);
        Assert.Equal(6_000m, azure.Premium);
        Assert.Equal(51_000m, azure.Median);
    }

    [Fact]
    public void Skill_premium_skips_skills_without_enough_comparable_roles_and_ignores_day_rates()
    {
        var roles = new List<RoleView>();
        for (var i = 0; i < 10; i++) roles.Add(Role(Listing(title: "Senior Developer", description: "C# and SQL.", min: 60_000, max: 60_000).Read()));
        for (var i = 0; i < 9; i++) roles.Add(Role(Listing(title: "Senior Developer", description: "C# on Azure.", min: 70_000, max: 70_000).Read()));
        roles.Add(Role(Listing(title: "Senior Developer", description: "Azure contract.", min: 600, max: 650).Read()));
        // Lead Azure roles have no same-level baseline, so they can't be compared.
        for (var i = 0; i < 3; i++) roles.Add(Role(Listing(title: "Lead Developer", description: "Azure lead.", min: 90_000, max: 90_000).Read()));

        Assert.Empty(Insights.SkillPremiums(roles, [AzureSkill]));   // 9 comparable: the day rate and the leads don't count
        roles.Add(Role(Listing(title: "Senior Developer", description: "C# on Azure.", min: 70_000, max: 70_000).Read()));
        Assert.Single(Insights.SkillPremiums(roles, [AzureSkill]));
    }

    [Fact]
    public void Ghost_job_leaderboard_ranks_roles_by_reposts_then_age()
    {
        var once = Role(Listing(company: "Acme Recruitment", firstSeenDaysAgo: 20), Listing(company: "Acme Recruitment", firstSeenDaysAgo: 10));
        var twice = Role(Listing(company: "Bluefin Recruitment", firstSeenDaysAgo: 30), Listing(company: "Bluefin Recruitment", firstSeenDaysAgo: 20),
                         Listing(company: "Bluefin Recruitment", firstSeenDaysAgo: 5), Listing(company: "Acme Recruitment", firstSeenDaysAgo: 4));
        var olderOnce = Role(Listing(company: "Cobalt Recruitment", firstSeenDaysAgo: 40), Listing(company: "Cobalt Recruitment", firstSeenDaysAgo: 30));
        var never = Role(Listing(company: "Acme Recruitment", firstSeenDaysAgo: 3));

        var board = Insights.MostReposted([once, twice, olderOnce, never]);

        Assert.Equal([twice, olderOnce, once], board.Select(b => b.Role));
        Assert.Equal(2, board[0].Reposts);
        Assert.Equal(2, board[0].Advertisers);
    }

    [Fact]
    public void Aggregator_pickups_are_not_counted_as_an_advertisers_reposts()
    {
        // The same advert on Reed, then picked up by Adzuna nine days later: not a repost.
        var role = Role(Listing(company: "Acme Recruitment", firstSeenDaysAgo: 20),
                        Listing(company: "Acme Recruitment", firstSeenDaysAgo: 11, source: JobSource.Adzuna));

        var acme = Insights.Advertisers([role]).Single();

        Assert.Equal(0, acme.RepostedRoles);
        Assert.Equal(0, role.Cluster.RepostCount);
        Assert.Empty(Insights.TopReposters([role], minRoles: 1));
    }
}
