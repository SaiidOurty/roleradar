using RoleRadar.Core;
using RoleRadar.Web.Api.Contracts;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// F5 PR 5 (#35): "above market" on a role. Shown only for an advertised annual salary whose midpoint is above the 90th
/// percentile of its group (same category and level, else the category), each group needing 10 other roles. The role is
/// left out of its own group, roles listed in many places are in no group, and a role with a scam warning never shows it.
/// </summary>
public class AboveMarketTests
{
    private static RoleView Paid(int pay, string title = "Senior .NET Developer", string? period = "per annum", int lastSeenDaysAgo = 0)
    {
        var advert = Listing(title: title, min: pay, max: pay, description: "Building APIs for a retailer.");
        advert.SalaryType = period;
        advert.LastSeenAt = Now.AddDays(-lastSeenDaysAgo);
        return Role(advert);
    }

    /// <summary>Ten senior roles paying £50k–£59k: their 90th percentile is £58,100.</summary>
    private static List<RoleView> TenSeniors() => Enumerable.Range(0, 10).Select(i => Paid(50_000 + i * 1_000)).ToList();

    private static AboveMarket? PositionOf(RoleView role, IEnumerable<RoleView> others, Func<RoleView, bool>? live = null)
    {
        var all = others.Append(role).ToList();
        return AboveMarket.Mark(all, live ?? (_ => true)).Single(r => ReferenceEquals(r.Cluster, role.Cluster)).AboveMarket;
    }

    [Fact]
    public void A_salary_above_the_90th_percentile_of_its_level_and_category_is_above_market()
    {
        var position = PositionOf(Paid(70_000), TenSeniors());

        Assert.NotNull(position);
        Assert.Equal("Above 9 in 10 senior roles in .NET / C# that advertise pay (10 roles)", position.Text);
    }

    [Theory]
    [InlineData(56_750)]   // above the upper quarter, which was the first threshold: not enough now
    [InlineData(58_000)]   // just below the 90th percentile
    [InlineData(58_100)]   // level with it: not above
    public void A_salary_at_or_below_the_90th_percentile_is_not(int pay) =>
        Assert.Null(PositionOf(Paid(pay), TenSeniors()));

    [Fact]
    public void The_role_is_left_out_of_its_own_group()
    {
        var nine = TenSeniors().Take(9);   // with the role itself it would be 10, but it never counts towards its own group

        Assert.Null(PositionOf(Paid(70_000), nine));
    }

    [Fact]
    public void Too_few_at_its_level_falls_back_to_the_category_and_names_it()
    {
        var others = TenSeniors().Take(5).Concat(Enumerable.Range(0, 5).Select(i => Paid(50_000 + i * 1_000, title: "Junior .NET Developer")));

        Assert.Equal("Above 9 in 10 roles in .NET / C# that advertise pay (10 roles)", PositionOf(Paid(70_000), others)!.Text);
        Assert.Null(PositionOf(Paid(70_000), TenSeniors().Take(4)));   // not even the category has 10
    }

    [Fact]
    public void A_role_naming_no_level_compares_with_its_category()
    {
        Assert.Equal("Above 9 in 10 roles in .NET / C# that advertise pay (10 roles)", PositionOf(Paid(70_000, title: ".NET Developer"), TenSeniors())!.Text);
    }

    [Theory]
    [InlineData(null)]          // the period is inferred: not advertised as a salary
    [InlineData("per day")]     // a day rate
    public void Only_an_advertised_annual_salary_can_be_above_market(string? period) =>
        Assert.Null(PositionOf(Paid(period is null ? 70_000 : 900, period: period), TenSeniors()));

    [Fact]
    public void An_estimated_salary_never_is()
    {
        var unpaid = Role(Listing(min: null, max: null)) with { EstimatedSalary = new SalaryEstimate(80_000, 90_000, 100_000, 12) };

        Assert.Null(PositionOf(unpaid, TenSeniors()));
    }

    [Fact]
    public void The_scam_check_wins()
    {
        var tooGood = Paid(70_000) with { Signal = new RoleSignal(20, Verdict.TreatWithCaution, [new SignalFlag("scam.unrealistic-pay", FlagSeverity.Warning, "…")]) };

        Assert.Null(PositionOf(tooGood, TenSeniors()));
    }

    [Fact]
    public void The_group_holds_only_advertised_stated_period_salaries()
    {
        var inferred = Enumerable.Range(0, 10).Select(i => Paid(50_000 + i * 1_000, period: null));                   // period read by size
        var estimated = Enumerable.Range(0, 10).Select(_ => Role(Listing(min: null, max: null)) with { EstimatedSalary = new SalaryEstimate(40_000, 45_000, 50_000, 12) });

        Assert.Null(PositionOf(Paid(70_000), inferred));
        Assert.Null(PositionOf(Paid(70_000), estimated));
        Assert.Equal(10, PositionOf(Paid(70_000), TenSeniors().Concat(inferred))!.Roles);   // only the ten stated ones count
    }

    [Fact]
    public void Roles_listed_in_many_places_are_left_out_of_the_groups()
    {
        var templates = TenSeniors().Select(r => r with { Spread = new PlaceSpread("ITOL Recruit", 12) }).ToList();

        Assert.Null(PositionOf(Paid(70_000), templates));
        Assert.Equal(10, PositionOf(Paid(70_000), TenSeniors().Concat(templates))!.Roles);   // only the ten others count
    }

    [Fact]
    public void Only_live_roles_make_up_the_group()
    {
        var stale = Enumerable.Range(0, 10).Select(i => Paid(50_000 + i * 1_000, lastSeenDaysAgo: 30));

        Assert.Null(PositionOf(Paid(70_000), stale, r => r.Cluster.LastSeenAt >= Now.AddDays(-14)));
    }

    [Fact]
    public void The_card_shows_a_short_chip_and_the_api_is_unchanged()
    {
        var role = AboveMarket.Mark(TenSeniors().Append(Paid(70_000)).ToList(), _ => true).Last();

        Assert.Equal("Above market", UiFormat.AboveMarketChip);
        Assert.NotNull(role.AboveMarket);
        Assert.DoesNotContain("payPosition", System.Text.Json.JsonSerializer.Serialize(RoleSummary.From(role), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
    }
}

/// <summary>Found by the p90 threshold test: a percentile on a value must be that value exactly.</summary>
public class PercentileTests
{
    [Theory]
    [InlineData(0.9, 58_100)]
    [InlineData(0.75, 56_750)]
    [InlineData(0.1, 50_900)]
    [InlineData(0.5, 54_500)]
    public void A_percentile_is_exact_in_decimal(double p, int expected) =>
        Assert.Equal(expected, Pay.Percentile(Enumerable.Range(0, 10).Select(i => 50_000m + i * 1_000).ToList(), p));
}
