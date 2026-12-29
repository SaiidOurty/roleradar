using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using RoleRadar.Core;

namespace RoleRadar.Web;

/// <summary>Every figure the insights page shows for one snapshot and category, apart from the daily history.</summary>
public sealed record InsightsReport(
    IReadOnlyList<RoleView> Live,
    bool HasSponsors,
    IReadOnlyList<CategorySummary>? ByCategory,
    IReadOnlyList<SkillCount> Skills,
    IReadOnlyList<SkillPremium> Premiums,
    IReadOnlyList<SponsorCount> TopSponsors,
    WorkPatternSummary WorkPatterns,
    IReadOnlyList<RepostedRole> Reposted,
    IReadOnlyList<AdvertiserReport> Reposters,
    IReadOnlyList<SalaryBucket> BySeniority,
    double WithoutLevel,
    IReadOnlyList<SalaryBucket> ByRegion,
    IReadOnlyList<SalaryBucket>? PayByCategory,
    IReadOnlyList<SalaryBucket>? DayRatesByCategory,
    IReadOnlyList<SalaryBucket> ByMode,
    IReadOnlyList<OnsComparison> Ons,
    PayStatedSummary PayStated,
    IReadOnlyList<PayStatedRow> PayBySkill,
    IReadOnlyList<AdvertiserReport> MostOpen,
    IReadOnlyList<AdvertiserReport> LeastOpen,
    IReadOnlyList<SkillCount>? SkillAreaTotals = null,
    int RolesReadForSkills = 0);

/// <summary>
/// The insights figures, worked out once per snapshot and category and reused until the next snapshot (#140). They used
/// to be recalculated over every live role on every request. Reports live as long as their snapshot does.
/// </summary>
public sealed class InsightsReports(UkRegions regions)
{
    /// <summary>How many advertisers each pay transparency table lists.</summary>
    public const int PayBoardSize = 8;

    private readonly ConditionalWeakTable<MarketSnapshot, ConcurrentDictionary<string, Lazy<InsightsReport>>> _reports = new();

    /// <param name="category">A category key, already resolved; null for all of tech.</param>
    public InsightsReport Get(MarketSnapshot snapshot, string? category) =>
        _reports.GetValue(snapshot, _ => new(StringComparer.Ordinal))
            .GetOrAdd(category ?? "", _ => new Lazy<InsightsReport>(() => Build(snapshot, category)))
            .Value;

    private InsightsReport Build(MarketSnapshot snapshot, string? category)
    {
        var roles = snapshot.RolesIn(category).ToList();
        var live = snapshot.LiveRolesIn(category).ToList();
        // All of tech counts the one skills list (round 3, PR 05): every skill once, no second name for the same thing.
        var skills = Categories.Find(category)?.Skills ?? SkillNeeds.Vocabulary;
        var mostOpen = Insights.PayStatedByAdvertiser(live, kindOf: snapshot.KindOf).Take(PayBoardSize).ToList();
        return new InsightsReport(
            Live: live,
            HasSponsors: snapshot.Sponsors is not null,
            ByCategory: category is null ? Insights.ByCategory(live) : null,
            Skills: Insights.Skills(live, skills).Take(25).ToList(),
            Premiums: Insights.SkillPremiums(live, skills).Take(20).ToList(),
            TopSponsors: Insights.TopSponsors(live, snapshot.EmployerSponsor),
            WorkPatterns: Insights.WorkPatterns(live),
            Reposted: Insights.MostReposted(live),
            Reposters: Insights.TopReposters(roles),
            BySeniority: Insights.SalaryBySeniority(live),
            WithoutLevel: Insights.SalariedWithoutLevelShare(live),
            ByRegion: Insights.SalaryByRegion(live, place => snapshot.PointOf(place) is { } point ? regions.Of(point) : null),
            PayByCategory: category is null ? Insights.PayByCategory(live) : null,
            DayRatesByCategory: category is null ? Insights.DayRatesByCategory(live) : null,
            ByMode: Insights.SalaryByWorkMode(live),
            Ons: OnsBenchmarks.Compare(live),
            PayStated: Insights.PayStated(live, snapshot.KindOf),
            PayBySkill: Insights.PayStatedBySkill(live, skills).Take(20).ToList(),
            MostOpen: mostOpen,
            // The least open, leaving out any already listed as most open when few advertisers qualify.
            LeastOpen: Insights.PayHiddenByAdvertiser(live, kindOf: snapshot.KindOf).Where(a => !mostOpen.Contains(a)).Take(PayBoardSize).ToList(),
            SkillAreaTotals: category is null ? Insights.SkillAreaTotals(live) : null,
            RolesReadForSkills: Insights.RolesReadForSkills(live));
    }
}
