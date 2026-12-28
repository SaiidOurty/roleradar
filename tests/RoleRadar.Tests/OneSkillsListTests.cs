using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Round 3, PR 05: one skills list, with no skill under two names, a stricter AI rule, and clearance as a requirement.</summary>
public class OneSkillsListTests
{
    private static Skill Named(string name) => SkillNeeds.Vocabulary.Single(s => s.Name == name);

    [Fact]
    public void No_skill_appears_under_two_names()
    {
        var names = Categories.AllSkills.Select(s => s.Name).ToList();

        Assert.DoesNotContain("C# / .NET", names);
        Assert.DoesNotContain("JavaScript / TypeScript", names);
        Assert.DoesNotContain("LLMs / generative AI", names);
        Assert.DoesNotContain("Xamarin / MAUI", names);
        Assert.Equal(Categories.AllSkills.Count, SkillNeeds.Vocabulary.Count);
    }

    [Fact]
    public void Insights_for_all_of_tech_show_csharp_once()
    {
        var roles = new[] { Role(Listing("Senior C# Developer", description: "C# and JavaScript with TypeScript.").Read()) };

        var skills = Insights.Skills(roles, SkillNeeds.Vocabulary).Select(s => s.Skill).ToList();

        Assert.Single(skills, s => s.StartsWith("C#", StringComparison.Ordinal));
        Assert.Contains("JavaScript", skills);
        Assert.Contains("TypeScript", skills);
    }

    [Fact]
    public void Area_totals_count_each_role_once()
    {
        var roles = new[]
        {
            Role(Listing("Senior C# Developer", description: "Blazor and Entity Framework.").Read()),
            Role(Listing("Data Analyst", description: "SQL and Power BI.").Read()),
        };

        var dotnet = Insights.SkillAreaTotals(roles).Single(a => a.Skill == ".NET");

        Assert.Equal((1, 0.5), (dotnet.Roles, dotnet.Share));
    }

    [Theory]
    // Connells' C# advert: using AI tools isn't an AI skill.
    [InlineData("Use AI to improve productivity across the team.", false)]
    [InlineData("You'll use AI-assisted tools such as Copilot day to day.", false)]
    [InlineData("We're an AI-first company.", false)]
    [InlineData("Experience building LLM-powered features with RAG.", true)]
    [InlineData("You'll be building AI agents for our customers.", true)]
    [InlineData("Machine learning experience is a plus.", true)]
    [InlineData("Integrate generative AI into our products.", true)]
    [InlineData("Work as an AI engineer on our platform.", true)]
    public void Ai_counts_only_when_the_advert_asks_for_work_with_models(string text, bool expected) =>
        Assert.Equal(expected, Named("AI / LLMs").IsMentionedIn(Listing("Developer", description: text)));

    [Fact]
    public void Security_clearance_is_a_requirement_not_a_skill()
    {
        Assert.DoesNotContain(SkillNeeds.Vocabulary, s => s.Name == "Security clearance");
        Assert.NotEmpty(HardRequirements.In("Active SC Clearance Required."));
    }
}
