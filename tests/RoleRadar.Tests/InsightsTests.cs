using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class InsightsTests
{
    private static RoleView Role(params JobListing[] listings) =>
        new(new RoleCluster { Key = listings[0].SourceKey, Listings = listings }, new RoleSignal(70, Verdict.LikelyReal, []), null);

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

        var skills = Insights.Skills(roles, Categories.Default.Skills).ToDictionary(s => s.Skill);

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
        Assert.Equal(2, senior.Roles);
        Assert.Equal(75_000, senior.Median);
    }

    [Fact]
    public void Salary_by_place_needs_enough_roles_per_town()
    {
        var roles = Enumerable.Range(0, 3).Select(i => Role(Listing(location: "Leeds", min: 50_000 + i * 1000, max: 50_000 + i * 1000)))
            .Append(Role(Listing(location: "York"))).ToList();

        var places = Insights.SalaryByPlace(roles);

        Assert.Equal("Leeds", Assert.Single(places).Label);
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
}
