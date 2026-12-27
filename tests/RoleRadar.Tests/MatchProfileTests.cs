using RoleRadar.Core;

namespace RoleRadar.Tests;

/// <summary>F6.1 (#209): the profile a visitor keeps in their browser, cleaned like any saved data anyone could edit.</summary>
public class MatchProfileTests
{
    private static readonly VisitorLocation Leeds = new("Leeds", new GeoPoint(53.8, -1.55), false);

    [Fact]
    public void An_empty_profile_has_nothing_to_match_on()
    {
        Assert.True(new MatchProfile().IsEmpty);
        Assert.True(MatchProfile.Clean(null).IsEmpty);
        Assert.False(new MatchProfile(Level: Seniority.Senior).IsEmpty);
    }

    [Fact]
    public void Skills_are_kept_only_when_role_radar_reads_them_under_its_own_spelling()
    {
        var known = SkillNeeds.Vocabulary.Take(2).Select(s => s.Name).ToList();

        var clean = MatchProfile.Clean(new(Skills: [known[0].ToUpperInvariant(), " " + known[1] + " ", known[0], "Juggling", null!]));

        Assert.Equal(known, clean.Skills);
        Assert.Equal(MatchProfile.MaxSkills, MatchProfile.Clean(new(Skills: SkillNeeds.Vocabulary.Select(s => s.Name).ToList())).Skills!.Count);
    }

    [Fact]
    public void Titles_are_trimmed_cut_and_limited()
    {
        var clean = MatchProfile.Clean(new(Titles: MatchProfile.SplitTitles(" Data Engineer , data engineer,, Analytics Engineer," + new string('x', 90) + ",A,B,C")));

        Assert.Equal(MatchProfile.MaxTitles, clean.Titles!.Count);
        Assert.Equal(["Data Engineer", "Analytics Engineer"], clean.Titles.Take(2));
        Assert.Equal(MatchProfile.MaxTitleLength, clean.Titles[2].Length);
    }

    [Theory]
    [InlineData(-5, null)]
    [InlineData(0, null)]
    [InlineData(55_000.4, 55_000.0)]
    [InlineData(2_000_000, null)]
    public void Pay_must_be_above_zero_and_within_reason(double given, double? kept) =>
        Assert.Equal((decimal?)kept, MatchProfile.Clean(new(MinSalary: (decimal)given)).MinSalary);

    [Fact]
    public void Unknown_levels_and_patterns_are_dropped_and_a_radius_needs_a_place_and_an_offered_value()
    {
        var clean = MatchProfile.Clean(new(Level: Seniority.Unknown, Modes: [WorkMode.Unknown, WorkMode.Remote, WorkMode.Hybrid, WorkMode.Remote, (WorkMode)42], Radius: 10));

        Assert.Null(clean.Level);
        Assert.Equal([WorkMode.Remote, WorkMode.Hybrid], clean.Modes);
        Assert.Null(clean.Radius);   // no place
        Assert.Equal(10, MatchProfile.Clean(new(Near: Leeds, Radius: 10)).Radius);
        Assert.Null(MatchProfile.Clean(new(Near: Leeds, Radius: 7)).Radius);
        Assert.Equal(RoleQuery.DefaultRadius, MatchProfile.Clean(new(Near: Leeds)).RadiusMiles);
    }

    [Fact]
    public void A_place_with_an_impossible_point_or_label_is_dropped()
    {
        Assert.Null(MatchProfile.Clean(new(Near: Leeds with { Point = new GeoPoint(123, 0) })).Near);
        Assert.Null(MatchProfile.Clean(new(Near: Leeds with { Label = new string('x', 300) })).Near);
        Assert.Equal(Leeds, MatchProfile.Clean(new(Near: Leeds)).Near);
    }

    [Fact]
    public void A_profile_survives_the_trip_through_the_browser_as_json()
    {
        var profile = MatchProfile.Clean(new([SkillNeeds.Vocabulary[0].Name], Seniority.Mid, 50_000, 450, Leeds, 25, [WorkMode.Remote], ["Platform Engineer"]));
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);

        var back = MatchProfile.Clean(System.Text.Json.JsonSerializer.Deserialize<MatchProfile>(System.Text.Json.JsonSerializer.Serialize(profile, options), options));

        Assert.Equal(profile.Skills, back.Skills);
        Assert.Equal((profile.Level, profile.MinSalary, profile.MinDayRate, profile.Near, profile.Radius), (back.Level, back.MinSalary, back.MinDayRate, back.Near, back.Radius));
        Assert.Equal(profile.Modes, back.Modes);
        Assert.Equal(profile.Titles, back.Titles);
    }

    [Fact]
    public void The_form_offers_every_skill_once_by_area_with_csharp_under_dotnet()
    {
        // Round 3, PR 05: the profile page had no C#, .NET, JavaScript, Git, HTML/CSS or Java.
        var offered = SkillAreas.All.SelectMany(a => a.Skills).ToList();

        Assert.Empty(SkillAreas.Unknown());
        Assert.Equal(offered.Count, offered.Distinct().Count());
        Assert.Equal(SkillNeeds.Vocabulary.Count, offered.Count);
        Assert.Contains("C#", SkillAreas.All.Single(a => a.Name == ".NET").Skills);
        Assert.All(["JavaScript", "Git", "HTML / CSS", "Java"], s => Assert.Contains(s, offered));
    }
}
