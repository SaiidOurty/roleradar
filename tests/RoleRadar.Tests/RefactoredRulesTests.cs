using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// Rules that used to be repeated in several places, or worked out inside pages, and now live once in Core.
/// </summary>
public class RefactoredRulesTests
{
    [Theory]
    [InlineData(400, 600, null)]          // a day rate
    [InlineData(2_000, 2_000, null)]      // the ceiling is still a day rate
    [InlineData(50_000, 60_000, 55_000)]
    public void Without_a_stated_period_only_annual_salaries_have_an_annual_midpoint(int min, int max, int? midpoint) =>
        Assert.Equal(midpoint is null ? null : (decimal?)midpoint, Insights.RoleMidpoint(TestData.Role(TestData.Listing(min: min, max: max))));

    [Fact]
    public void Median_interpolates_and_is_null_for_nothing()
    {
        Assert.Equal(55_000m, Pay.Median([50_000m, 60_000m]));
        Assert.Equal(60_000m, Pay.Median([70_000m, 50_000m, 60_000m]));   // order doesn't matter
        Assert.Null(Pay.Median([]));
        Assert.Equal(57_500m, Pay.Round(57_400m));
    }

    [Fact]
    public void A_role_counts_as_a_contract_by_the_same_day_rate_ceiling_salaries_use()
    {
        Assert.True(WorkArrangements.Read(Listing(min: Pay.DayRateCeiling, max: Pay.DayRateCeiling, description: "Build APIs.")).Contract);
        Assert.False(WorkArrangements.Read(Listing(min: Pay.DayRateCeiling + 1, max: 60_000, description: "Build APIs.")).Contract);
    }

    [Fact]
    public void A_skill_is_mentioned_in_the_title_or_the_snippet()
    {
        var azure = new Skill("Azure", new System.Text.RegularExpressions.Regex(@"\bazure\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        var role = Cluster(Listing(title: "Azure Developer", description: "C#."), Listing(description: "C# on Azure."), Listing(description: "C# and SQL."));

        Assert.True(azure.IsMentionedBy(role));
        Assert.Equal(2, azure.AdvertsMentioning(role));
    }

    [Fact]
    public void Reposts_by_one_advertiser_use_the_same_rule_as_the_role()
    {
        var role = Cluster(
            Listing(company: "Acme Recruitment", firstSeenDaysAgo: 30),
            Listing(company: "Acme Recruitment", firstSeenDaysAgo: 10),
            Listing(company: "Bluefin Recruitment", firstSeenDaysAgo: 2));

        Assert.Equal(1, role.RepostCount);
        Assert.Equal(1, RoleCluster.CountReposts(role.Listings.Where(l => l.Company == "Acme Recruitment")));
        Assert.Equal(1, Assert.Single(Insights.Advertisers([Role(role)]), a => a.Name == "Acme Recruitment").RepostedRoles);
    }

    [Fact]
    public void Timeline_does_not_call_an_advertisers_copy_on_another_board_a_repost()
    {
        // Acme posts on Reed, and an aggregator picks the advert up on Adzuna ten days later: the role's repost count
        // is 0, and its timeline must agree rather than show "Re-posted as new".
        var role = Cluster(
            Listing(company: "Acme Recruitment", firstSeenDaysAgo: 20, source: JobSource.Reed),
            Listing(company: "Acme Recruitment", firstSeenDaysAgo: 10, source: JobSource.Adzuna));

        Assert.Equal(0, role.RepostCount);
        Assert.DoesNotContain(Insights.Timeline(role), e => e.Kind is TimelineEventKind.Repost or TimelineEventKind.NewAdvertiser);
    }

    [Fact]
    public void Liveness_comes_from_the_snapshot_window()
    {
        var fresh = Listing();
        var old = Listing(title: "Senior Python Developer", description: "Django and PostgreSQL APIs for a fintech start-up.");
        old.LastSeenAt = Now.AddDays(-10);
        var snapshot = MarketAnalyzer.Analyze([fresh, old], Now) with { LiveSince = Now.AddDays(-3) };

        var live = Assert.Single(snapshot.LiveRoles);
        Assert.Same(fresh, Assert.Single(live.Cluster.Listings));
        Assert.Same(live, snapshot.Find(live.Cluster.Key));
        Assert.Null(snapshot.Find("no-such-role"));
        Assert.Equal(2, MarketAnalyzer.Analyze([fresh, old], Now).LiveRoles.Count());   // no window set: all live
    }

    [Fact]
    public void An_application_finds_its_role_by_key_or_by_a_shared_advert()
    {
        var first = Listing();
        var later = Listing();
        var role = Role(first, later);
        var other = Role(Listing(title: "Senior Java Developer"));
        var byAdvert = new AppliedRole("old-key", "Senior .NET Developer", [later.SourceKey], null, Now);

        Assert.Same(role, Applications.FindRole([other, role], byAdvert));
        Assert.Same(other, Applications.FindRole([role, other], byAdvert with { Key = other.Cluster.Key }));
        Assert.Null(Applications.FindRole([other], byAdvert));
    }

    [Fact]
    public void Work_patterns_count_stated_modes_office_days_and_ir35()
    {
        var roles = new[]
        {
            Role(Listing(description: "This is a fully remote role open to candidates across the UK.")),
            Role(Listing(description: "Hybrid working, 2 days a week in the office.")),
            Role(Listing(description: "This role is hybrid with three days per week on site.")),
            Role(Listing(description: "Contract role, outside IR35.", min: 500, max: 550)),
            Role(Listing(description: "Build APIs.")),
        };

        var w = Insights.WorkPatterns(roles);

        Assert.Equal(5, w.Roles);
        Assert.Equal([(WorkMode.Remote, 1), (WorkMode.Hybrid, 2), (WorkMode.Office, 0)], w.Modes);
        Assert.Equal(3, w.Stated);
        Assert.Equal(3, w.MedianOfficeDays);
        Assert.Equal(1, w.Contracts);
        Assert.Equal(1, w.OutsideIr35);
        Assert.Equal(0, w.Ir35NotStated);
    }

    [Fact]
    public void Category_summary_has_median_pay_and_shares_per_category()
    {
        var roles = Enumerable.Range(0, 5).Select(_ => Role(Listing(min: 50_000, max: 50_000)))
            .Concat(Enumerable.Range(0, 5).Select(_ => Role(Listing(min: 60_000, max: 60_000))))
            .Append(Role(Listing(min: null, max: null)))
            .ToList();

        var dotnet = Assert.Single(Insights.ByCategory(roles));

        Assert.Equal(Categories.DotNetKey, dotnet.Category.Key);
        Assert.Equal(11, dotnet.Roles);
        var pay = Assert.Single(Insights.PayByCategory(roles));   // its pay moved to its own table (F5 PR 4)
        Assert.Equal((10, 55_000m), (pay.Roles, pay.Median!.Value));
        Assert.Equal(1 / 11.0, dotnet.HiddenSalaryShare, 3);
        Assert.Equal(0, dotnet.SponsoredShare);
    }

    [Fact]
    public void Comparable_pay_uses_the_estimate_only_when_no_salary_is_stated()
    {
        var estimate = new SalaryEstimate(50_000, 55_000, 60_000, 5);
        Assert.Equal(65_000m, Insights.ComparablePay(Role(Listing(min: 60_000, max: 70_000)) with { EstimatedSalary = estimate }));
        Assert.Equal(55_000m, Insights.ComparablePay(Role(Listing(min: null, max: null)) with { EstimatedSalary = estimate }));
        Assert.Null(Insights.ComparablePay(Role(Listing(min: 500, max: 600)) with { EstimatedSalary = estimate }));   // a day rate
    }

    [Fact]
    public void Verdicts_read_the_same_everywhere() =>
        Assert.Equal(["Likely real", "Mixed signals", "Treat with caution"], Enum.GetValues<Verdict>().Select(v => v.Label()));
}
