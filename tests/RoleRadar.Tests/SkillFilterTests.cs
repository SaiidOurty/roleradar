using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>#162 (Feature 1b): tick the skills you have and hide roles that need an essential skill you don't.</summary>
public class SkillFilterTests
{
    private static RoleView RoleNeeding(string title, string? skillNeeds)
    {
        var listing = Listing(title);
        listing.SkillNeeds = skillNeeds;
        return Role(listing);
    }

    private static readonly RoleView DataAnalyst = RoleNeeding("Data Analyst", "+SQL;+Power BI;~Python");
    private static readonly RoleView BackEnd = RoleNeeding("Back End Developer", "+C#;~Azure");
    private static readonly RoleView OnlyNice = RoleNeeding("Tester", "~Selenium");
    private static readonly RoleView NotReadYet = RoleNeeding("Support Engineer", null);
    private static readonly RoleView[] All = [DataAnalyst, BackEnd, OnlyNice, NotReadYet];

    private static string[] Titles(RoleQuery query) => query.Apply(All).Select(r => r.Cluster.Title).ToArray();

    [Fact]
    public void Roles_needing_an_essential_skill_you_dont_have_are_hidden()
    {
        Assert.Equal(["Back End Developer"], Titles(new RoleQuery(Skills: SkillSet.Of("C#"))));
        Assert.Equal(["Data Analyst"], Titles(new RoleQuery(Skills: SkillSet.Of("SQL", "Power BI"))));
        Assert.Equal(["Back End Developer", "Tester", "Support Engineer"], Titles(new RoleQuery(Skills: SkillSet.Of("C#"), IncludeUnknownSkills: true)));
    }

    [Fact]
    public void Missing_a_nice_to_have_skill_never_hides_a_role() =>
        Assert.Contains("Data Analyst", Titles(new RoleQuery(Skills: SkillSet.Of("SQL", "Power BI"))));   // no Python

    [Fact]
    public void Roles_not_read_for_skills_yet_and_roles_with_no_essential_skills_are_left_out_unless_asked_for()
    {
        // Round 4, PR 04: they used to pass every skills filter, so ticking C# showed 322 roles when 18 asked for it.
        Assert.Empty(Titles(new RoleQuery(Skills: SkillSet.Of("Rust"))));
        Assert.Equal(["Tester", "Support Engineer"], Titles(new RoleQuery(Skills: SkillSet.Of("Rust"), IncludeUnknownSkills: true)));
        Assert.Equal(2, new RoleQuery(Skills: SkillSet.Of("Rust")).UnknownSkillsLeftOut(All));
        Assert.Equal(0, new RoleQuery(Skills: SkillSet.Of("Rust"), IncludeUnknownSkills: true).UnknownSkillsLeftOut(All));
        Assert.Equal(0, new RoleQuery().UnknownSkillsLeftOut(All));
    }

    [Fact]
    public void Ticking_nothing_hides_nothing()
    {
        Assert.Equal(4, Titles(new RoleQuery()).Length);
        Assert.Equal(4, Titles(new RoleQuery(Skills: SkillSet.Of())).Length);
        Assert.Null(SkillSet.Parse("", out _));
    }

    [Fact]
    public void Skill_names_match_whatever_their_case()
    {
        var set = SkillSet.Parse("sql|POWER BI", out var unknown)!;

        Assert.Empty(unknown);
        Assert.Contains("Data Analyst", Titles(new RoleQuery(Skills: set)));
        Assert.Equal("Power BI|SQL", set.ToString());
    }

    [Fact]
    public void Two_sets_with_the_same_skills_are_equal_in_any_order()
    {
        Assert.Equal(SkillSet.Of("SQL", "C#"), SkillSet.Of("c#", "SQL"));
        Assert.Equal(SkillSet.Of("SQL", "C#").GetHashCode(), SkillSet.Of("c#", "SQL").GetHashCode());
        Assert.NotEqual(SkillSet.Of("SQL"), SkillSet.Of("SQL", "C#"));
    }

    [Fact]
    public void The_list_offers_the_essential_skills_its_roles_ask_for_most()
    {
        var alsoSql = RoleNeeding("BI Developer", "+SQL;+Tableau");

        Assert.Equal(["SQL", "C#", "Power BI"], SkillNeeds.MostAskedEssential([DataAnalyst, BackEnd, OnlyNice, NotReadYet, alsoSql], 3));
    }
}
