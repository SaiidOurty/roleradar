using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>F6.2 (#210): the match rule, part by part, and what missing information does to it.</summary>
public class RoleMatchTests
{
    private static readonly VisitorLocation Cambridge = new("Cambridge", new GeoPoint(52.205, 0.119), false);
    private static readonly Dictionary<string, GeoPoint> Points = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Cambridge"] = new(52.205, 0.119), ["Ely"] = new(52.399, 0.262), ["London"] = new(51.507, -0.128), ["Leeds"] = new(53.8, -1.55), ["Peterborough"] = new(52.573, -0.249), ["Sheffield"] = new(53.381, -1.470),
    };
    private static GeoPoint? PointOf(string place) => Points.TryGetValue(place, out var p) ? p : null;

    private static RoleView Advert(string title = "Senior .NET Developer", string location = "Cambridge", decimal? min = 60_000, decimal? max = 70_000,
        string? salaryType = "per annum", string? description = null, string[]? stack = null)
    {
        var l = Listing(title: title, location: location, min: min, max: max, description: description);
        l.SalaryType = salaryType;
        // A stack stands for skills read from the advert (round 3, PR 04: skills from the title alone don't count).
        if (stack is not null) l.SkillNeeds = string.Join(";", stack.Select(s => "+" + s));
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
        Assert.Equal((MatchState.Partly, "You have 2 of its 4 essential skills (not Kubernetes, Terraform)", 0.5), (partly.State, partly.Text, partly.Fraction));
        Assert.Equal(MatchState.Met, Part(profile, Advert(stack: ["C#", "Azure", "SQL Server"]), MatchPart.Skills).State);
        // Round 3, PR 04: one known skill can't earn full marks (reed-57685786, a Laravel role, scored 93 on React alone).
        var one = Part(profile, Advert(stack: ["C#"]), MatchPart.Skills);
        Assert.Equal((MatchState.Partly, 1.0 / 3), (one.State, one.Fraction));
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
        Assert.Equal(MatchState.Missed, Part(profile, Advert(location: "London"), MatchPart.Distance).State);   // about 50 miles: beyond is a miss (round 3, PR 04)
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
        Assert.Equal(MatchState.Missed, Part(profile, Advert(title: "Senior React Developer"), MatchPart.Title).State);   // "developer" isn't enough
        Assert.Equal(MatchState.Missed, Part(profile, Advert(title: "Data Analyst"), MatchPart.Title).State);
    }

    [Fact]
    public void Missing_information_neither_lifts_a_role_to_the_top_nor_sinks_it()
    {
        var profile = new MatchProfile(Skills: ["C#", "Azure", "SQL Server"], MinSalary: 60_000, Level: Seniority.Senior, Modes: [WorkMode.Remote]);

        var unknown = RoleMatching.Of(profile, Advert(title: ".NET Developer", min: null, max: null, stack: []), PointOf)!;
        var perfect = RoleMatching.Of(profile, Advert(stack: ["C#", "Azure", "SQL Server"], description: "Fully remote. Building APIs for a retailer."), PointOf)!;
        var poor = RoleMatching.Of(profile, Advert(title: "Junior .NET Developer", min: 30_000, max: 35_000, stack: ["Go"], description: "Office based in Cambridge, five days a week."), PointOf)!;

        Assert.Equal(50, unknown.Score);
        Assert.Equal(4, unknown.NotStated.Count());
        Assert.Equal(100, perfect.Score);
        Assert.Equal(0, poor.Score);
    }

    [Fact]
    public void The_score_is_the_weighted_share_of_the_parts_asked_about()
    {
        // Skills: 1 of the 2 known, counted out of at least 3 (30 x 1/3 = 10), and level met (15 x 1), of 45: 25/45 = 56.
        var match = RoleMatching.Of(new MatchProfile(Skills: ["C#"], Level: Seniority.Senior), Advert(stack: ["C#", "Go"]), PointOf)!;
        Assert.Equal(56, match.Score);
        Assert.Equal(100, RoleMatching.Weights.Values.Sum());
    }

    // Round 3, PR 04: the tester's profile (Mid, £30k, Peterborough within 50 miles, every pattern, these titles and skills).
    private static readonly MatchProfile Tester = new(
        Skills: ["SQL", "ASP.NET Core", "React", "Blazor", "Entity Framework", "Docker", "CI/CD", "Unit testing", "Web API"],
        MinSalary: 30_000, Near: new VisitorLocation("Peterborough", new GeoPoint(52.573, -0.249), false), Radius: 50,
        Modes: [WorkMode.Remote, WorkMode.Hybrid, WorkMode.Office],
        Titles: [".NET Developer", "C# Developer", "SQL Developer", "Software Developer", "QA"],
        Levels: [Seniority.Mid]);

    [Fact]
    public void A_hybrid_role_76_miles_away_is_outside_the_area_and_capped()
    {
        // reed-57650691: Senior C# Software Engineer, Sheffield, hybrid: scored 85 with a 50-mile radius.
        var role = Advert(title: "Senior C# Software Engineer", location: "Sheffield", min: 50_000, max: 60_000,
            description: "Hybrid working, two days a week in our Sheffield office.");

        var match = RoleMatching.Of(Tester, role, PointOf)!;

        Assert.Equal(MatchState.Missed, match.Reasons.Single(r => r.Part == MatchPart.Distance).State);
        Assert.True(match.OutsideArea);
        Assert.Equal(RoleMatching.OutsideAreaCap, match.Score);
    }

    [Fact]
    public void Skills_taken_from_the_title_alone_are_not_stated_and_developer_alone_is_not_a_full_title_match()
    {
        // reed-57684222: Senior React Developer, Cambridge: scored 93 on "You have its one skill" (React, from the title)
        // and "Matches Software Developer" on the word "developer".
        var role = Advert(title: "Senior React Developer") with { Stack = ["React"] };   // advert not read: no skills from it

        var match = RoleMatching.Of(Tester, role, PointOf)!;

        Assert.Equal(MatchState.NotStated, match.Reasons.Single(r => r.Part == MatchPart.Skills).State);
        Assert.Equal(MatchState.Partly, match.Reasons.Single(r => r.Part == MatchPart.Title).State);
        Assert.True(match.Score < 80, $"scored {match.Score}");
    }

    [Fact]
    public void A_php_role_no_longer_scores_near_the_top_on_react_alone()
    {
        // reed-57685786: Full Stack Laravel/React Developer scored 93. Read in full, it names PHP and Laravel too.
        var role = Advert(title: "Full Stack Laravel/React Developer", stack: ["PHP", "Laravel", "React", "MySQL"]);

        var skills = RoleMatching.Of(Tester, role, PointOf)!.Reasons.Single(r => r.Part == MatchPart.Skills);

        Assert.Equal((MatchState.Partly, 0.25), (skills.State, skills.Fraction));
        Assert.True(RoleMatching.Of(Tester, role, PointOf)!.Score < 80);
    }

    [Theory]
    [InlineData("Junior .NET Developer", MatchState.Met)]
    [InlineData(".NET Developer - Mid Level", MatchState.Met)]
    [InlineData("Senior .NET Developer", MatchState.Partly)]
    [InlineData("Lead .NET Developer", MatchState.Missed)]
    public void Several_levels_can_be_ticked(string title, MatchState state) =>
        Assert.Equal(state, Part(new MatchProfile(Levels: [Seniority.Junior, Seniority.Mid]), Advert(title: title), MatchPart.Level).State);

    [Fact]
    public void A_profile_saved_with_one_level_keeps_it()
    {
        var cleaned = MatchProfile.Clean(new MatchProfile(Level: Seniority.Mid));
        Assert.Equal([Seniority.Mid], cleaned.AllLevels);
        Assert.Null(cleaned.Level);
    }

    [Fact]
    public void A_role_missing_a_must_have_says_so_and_ranks_below_the_rest()
    {
        var profile = Tester with { MustHaves = [MatchPart.Distance] };
        var far = RoleMatching.Of(profile, Advert(location: "Sheffield"), PointOf)!;
        var near = RoleMatching.Of(profile, Advert(location: "Cambridge", min: 20_000, max: 25_000), PointOf)!;

        Assert.Equal([MatchPart.Distance], far.MustHavesMissed);
        Assert.False(near.MissesMustHave);
        Assert.True(far.Rank < near.Rank);
        Assert.True(far.Rank < 0);
    }
}
