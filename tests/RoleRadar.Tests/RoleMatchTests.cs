using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>F6.2 (#210): the match rule, part by part, and what missing information does to it.</summary>
public class RoleMatchTests
{
    private static readonly VisitorLocation Cambridge = new("Cambridge", new GeoPoint(52.205, 0.119), false);
    private static readonly Dictionary<string, GeoPoint> Points = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Cambridge"] = new(52.205, 0.119), ["Ely"] = new(52.399, 0.262), ["London"] = new(51.507, -0.128), ["Leeds"] = new(53.8, -1.55),
    };
    private static GeoPoint? PointOf(string place) => Points.TryGetValue(place, out var p) ? p : null;

    private static RoleView Advert(string title = "Senior .NET Developer", string location = "Cambridge", decimal? min = 60_000, decimal? max = 70_000,
        string? salaryType = "per annum", string? description = null, string[]? stack = null)
    {
        var l = Listing(title: title, location: location, min: min, max: max, description: description);
        l.SalaryType = salaryType;
        return Role(Cluster(l)) with { Stack = stack };
    }

    private static MatchReason Part(MatchProfile profile, RoleView role, MatchPart part) =>
        Assert.Single(RoleMatching.Of(profile, role, PointOf)!.Reasons, r => r.Part == part);

    [Fact]
    public void An_empty_profile_has_no_match_and_blank_parts_never_count()
    {
        Assert.Null(RoleMatching.Of(new MatchProfile(), Advert(), PointOf));
        var match = RoleMatching.Of(new MatchProfile(Level: Seniority.Senior), Advert(), PointOf)!;
        Assert.Equal([MatchPart.Level], match.Reasons.Select(r => r.Part));
        Assert.Equal(100, match.Score);
    }

    [Fact]
    public void Skills_are_counted_against_what_the_role_asks_for_and_name_what_is_missing()
    {
        var profile = new MatchProfile(Skills: ["C#", "Azure", "SQL Server"]);

        var partly = Part(profile, Advert(stack: ["C#", "azure", "Kubernetes", "Terraform"]), MatchPart.Skills);
        Assert.Equal((MatchState.Partly, "You have 2 of its 4 skills (not Kubernetes, Terraform)", 0.5), (partly.State, partly.Text, partly.Fraction));
        Assert.Equal(MatchState.Met, Part(profile, Advert(stack: ["C#"]), MatchPart.Skills).State);
        Assert.Equal(MatchState.Missed, Part(profile, Advert(stack: ["Go", "Rust"]), MatchPart.Skills).State);
        Assert.Equal(MatchState.NotStated, Part(profile, Advert(stack: []), MatchPart.Skills).State);
    }

    [Fact]
    public void Pay_is_compared_with_the_minimum_of_the_same_kind_and_an_estimate_is_not_stated_pay()
    {
        var profile = new MatchProfile(MinSalary: 60_000, MinDayRate: 500);

        Assert.Equal((MatchState.Met, "£60,000 to £70,000 a year, at or above your £60,000"), (Part(profile, Advert(), MatchPart.Pay) is var met ? (met.State, met.Text) : default));
        Assert.Equal(MatchState.Partly, Part(profile, Advert(min: 55_000, max: 65_000), MatchPart.Pay).State);
        Assert.Equal(MatchState.Missed, Part(profile, Advert(min: 40_000, max: 50_000), MatchPart.Pay).State);
        Assert.Equal(MatchState.Met, Part(profile, Advert(min: 550, max: 600, salaryType: "per day"), MatchPart.Pay).State);

        var estimated = Advert(min: null, max: null) with { EstimatedSalary = new SalaryEstimate(90_000, 95_000, 100_000, 20) };
        Assert.Equal(MatchState.NotStated, Part(profile, estimated, MatchPart.Pay).State);   // an estimate never passes for stated pay
        Assert.Equal(MatchState.NotStated, Part(profile, Advert(min: null, max: null), MatchPart.Pay).State);
    }

    [Fact]
    public void A_salary_minimum_says_nothing_about_a_day_rate_role()
    {
        var match = RoleMatching.Of(new MatchProfile(MinSalary: 60_000, Level: Seniority.Senior), Advert(min: 550, max: 600, salaryType: "per day"), PointOf)!;
        Assert.DoesNotContain(match.Reasons, r => r.Part == MatchPart.Pay);
    }

    [Theory]
    [InlineData("Senior .NET Developer", MatchState.Met, "Senior, your level")]
    [InlineData("Lead .NET Developer", MatchState.Partly, "Lead, one level above yours")]
    [InlineData("Junior .NET Developer", MatchState.Missed, "Junior, 2 levels below yours")]
    [InlineData(".NET Developer", MatchState.NotStated, "Level not stated")]
    public void Level_is_compared_step_by_step(string title, MatchState state, string text)
    {
        var part = Part(new MatchProfile(Level: Seniority.Senior), Advert(title: title), MatchPart.Level);
        Assert.Equal((state, text), (part.State, part.Text));
    }

    [Fact]
    public void Distance_counts_remote_as_met_and_an_unlocated_role_as_not_stated()
    {
        var profile = new MatchProfile(Near: Cambridge, Radius: 25);

        Assert.Equal(MatchState.Met, Part(profile, Advert(location: "Ely"), MatchPart.Distance).State);
        Assert.Equal(MatchState.Partly, Part(profile, Advert(location: "London"), MatchPart.Distance).State);   // about 50 miles
        Assert.Equal(MatchState.Missed, Part(profile, Advert(location: "Leeds"), MatchPart.Distance).State);
        Assert.Equal(MatchState.Met, Part(profile, Advert(location: "Leeds", description: "Fully remote. Building APIs for a retailer."), MatchPart.Distance).State);
        Assert.Equal(MatchState.NotStated, Part(profile, Advert(location: "Atlantis"), MatchPart.Distance).State);
        Assert.StartsWith("About 15 miles from Cambridge, within your 25 miles", Part(profile, Advert(location: "Ely"), MatchPart.Distance).Text);
    }

    [Fact]
    public void Working_pattern_unknown_is_not_stated_rather_than_a_miss()
    {
        var profile = new MatchProfile(Modes: [WorkMode.Remote, WorkMode.Hybrid]);

        Assert.Equal(MatchState.Met, Part(profile, Advert(description: "Fully remote. Building APIs for a retailer."), MatchPart.WorkPattern).State);
        Assert.Equal(MatchState.NotStated, Part(profile, Advert(description: "Building APIs for a retailer."), MatchPart.WorkPattern).State);
    }

    [Fact]
    public void A_title_matches_fully_closely_or_not_at_all()
    {
        var profile = new MatchProfile(Titles: ["Platform Engineer", ".NET Developer"]);

        Assert.Equal(MatchState.Met, Part(profile, Advert(title: "Senior .NET Developer"), MatchPart.Title).State);
        Assert.Equal(MatchState.Partly, Part(profile, Advert(title: "Platform Architect"), MatchPart.Title).State);
        Assert.Equal(MatchState.Missed, Part(profile, Advert(title: "Data Analyst"), MatchPart.Title).State);
    }

    [Fact]
    public void Missing_information_neither_lifts_a_role_to_the_top_nor_sinks_it()
    {
        var profile = new MatchProfile(Skills: ["C#"], MinSalary: 60_000, Level: Seniority.Senior, Modes: [WorkMode.Remote]);

        var unknown = RoleMatching.Of(profile, Advert(title: ".NET Developer", min: null, max: null, stack: []), PointOf)!;
        var perfect = RoleMatching.Of(profile, Advert(stack: ["C#"], description: "Fully remote. Building APIs for a retailer."), PointOf)!;
        var poor = RoleMatching.Of(profile, Advert(title: "Junior .NET Developer", min: 30_000, max: 35_000, stack: ["Go"], description: "Office based in Cambridge, five days a week."), PointOf)!;

        Assert.Equal(50, unknown.Score);
        Assert.Equal(4, unknown.NotStated.Count());
        Assert.Equal(100, perfect.Score);
        Assert.Equal(0, poor.Score);
    }

    [Fact]
    public void The_score_is_the_weighted_share_of_the_parts_asked_about()
    {
        // Skills half met (30 x 0.5) and level met (15 x 1) of 45: 30/45 = 67.
        var match = RoleMatching.Of(new MatchProfile(Skills: ["C#"], Level: Seniority.Senior), Advert(stack: ["C#", "Go"]), PointOf)!;
        Assert.Equal(67, match.Score);
        Assert.Equal(100, RoleMatching.Weights.Values.Sum());
    }
}
