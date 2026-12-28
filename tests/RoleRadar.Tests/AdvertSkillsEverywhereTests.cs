using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// Round 4, PR 04: the match, Compare and Insights use the skills read from each full advert, not the few found in its
/// title and snippet. Made-up adverts, shaped like reed-57684222 (five essential skills, "React" in the title).
/// </summary>
public class AdvertSkillsEverywhereTests
{
    private static GeoPoint? NoPlace(string _) => null;

    private static RoleView Read(string title, string? skillNeeds, IReadOnlyList<string>? stack = null, string description = "A role.")
    {
        var listing = Listing(title: title, description: description);
        listing.SkillNeeds = skillNeeds;
        return Role(listing) with { Stack = stack };
    }

    private static readonly RoleView FiveSkills = Read("React Developer", "+AI / LLMs;+Git;+JavaScript;+React;+Web API;~Azure;~Docker", stack: ["React"]);

    private static MatchReason SkillsPart(MatchProfile profile, RoleView role) =>
        Assert.Single(RoleMatching.Of(profile, role, NoPlace)!.Reasons, r => r.Part == MatchPart.Skills);

    [Fact]
    public void The_match_names_every_essential_skill_the_advert_asks_for_not_just_the_title()
    {
        var reason = SkillsPart(new MatchProfile(Skills: ["React", "JavaScript", "Azure"]), FiveSkills);

        Assert.Equal(MatchState.Partly, reason.State);
        Assert.StartsWith("You have 2 of its 5 essential skills (not AI / LLMs, Git, Web API)", reason.Text);
        Assert.Equal(2 / 5.0, reason.Fraction, 3);
    }

    [Fact]
    public void Nice_to_have_skills_are_mentioned_but_never_deducted()
    {
        var all = new MatchProfile(Skills: ["AI / LLMs", "Git", "JavaScript", "React", "Web API"]);
        var plus = new MatchProfile(Skills: ["AI / LLMs", "Git", "JavaScript", "React", "Web API", "Azure"]);

        var reason = SkillsPart(all, FiveSkills);
        Assert.Equal(MatchState.Met, reason.State);
        Assert.Equal("You have all 5 of its essential skills; nice to have: you have 0 of 2", reason.Text);
        Assert.Equal(reason.Fraction, SkillsPart(plus, FiveSkills).Fraction);
        Assert.EndsWith("you have 1 of 2", SkillsPart(plus, FiveSkills).Text);
    }

    [Fact]
    public void A_read_advert_with_only_nice_to_haves_has_no_essential_skills_to_score()
    {
        var reason = SkillsPart(new MatchProfile(Skills: ["Docker"]), Read("Developer", "~Docker"));

        Assert.Equal((MatchState.NotStated, "No essential skills named in its adverts; nice to have: you have 1 of 1"), (reason.State, reason.Text));
    }

    [Fact]
    public void Compare_shows_essential_skills_and_marks_title_skills_when_none_are_known()
    {
        var unread = Read("React Developer", null, stack: ["React", "TypeScript"]);

        Assert.Equal(new[] { "AI / LLMs", "Git", "JavaScript", "React", "Web API" }, RoleComparison.SkillsOf(FiveSkills).Skills.Order(StringComparer.Ordinal));
        Assert.False(RoleComparison.SkillsOf(FiveSkills).FromTitle);
        Assert.Equal(new[] { "React", "TypeScript" }, RoleComparison.SkillsOf(unread).Skills);
        Assert.True(RoleComparison.SkillsOf(unread).FromTitle);

        var comparison = RoleComparison.Of([FiveSkills.Cluster.Key, unread.Cluster.Key], k => new[] { FiveSkills, unread }.FirstOrDefault(r => r.Cluster.Key == k));
        Assert.Equal(new[] { "React" }, comparison.SharedSkills.ToArray());
    }

    [Fact]
    public void Insights_count_skills_from_the_adverts_read_out_of_the_roles_read()
    {
        // The title and snippet name only C#: the adverts ask for Python and Azure too.
        RoleView[] roles =
        [
            Read("C# Developer", "+C#;+Python;~Azure", description: "C# role."),
            Read("C# Developer", "+C#;+Azure", description: "C# role."),
            Read("C# Developer", "", description: "C# role."),     // read, names none
            Read("C# Developer", null, description: "C# role."),   // not read yet: left out
        ];

        var skills = Insights.Skills(roles, Categories.AllSkills).ToDictionary(s => s.Skill);

        Assert.Equal(3, Insights.RolesReadForSkills(roles));
        Assert.Equal(2, skills["C#"].Roles);
        Assert.Equal(2 / 3.0, skills["C#"].Share, 3);
        Assert.Equal(2, skills["Azure"].Roles);                   // essential or nice to have
        Assert.Equal(1 / 3.0, skills["Python"].Share, 3);
        Assert.False(Insights.SkillsInTitlesAndSnippets(roles, Categories.AllSkills).Any(s => s.Skill == "Python"));
    }

    [Fact]
    public void Pay_by_skill_counts_only_adverts_whose_full_text_names_the_skill()
    {
        var roles = Enumerable.Range(0, 6).Select(i =>
        {
            var listing = Listing(company: $"Firm {i}", externalId: $"py-{i}", description: "A role.");
            listing.SkillNeeds = i < 5 ? "+Python" : null;
            return Role(listing);
        }).ToList();

        var python = Insights.PayStatedBySkill(roles, Categories.AllSkills).Single(r => r.Label == "Python");

        Assert.Equal(5, python.Adverts);
    }
}
