using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #163 (Feature 2): work mode, office days and seniority read from the full advert when the title and Reed's short
/// snippet don't say. The lines are paraphrases of the kinds of wording live adverts use.
/// </summary>
public class ArrangementTextTests
{
    private static IReadOnlyList<string> Codes(params string[] lines) => ArrangementText.Codes(string.Join('\n', lines)).ToList();

    [Theory]
    [InlineData("This role is fully remote, with occasional travel to London.", "mode.remote")]
    [InlineData("Location: Remote (UK)", "mode.remote")]
    [InlineData("This is a remote role open to candidates across the UK.", "mode.remote")]
    [InlineData("Largely remote working, with travel to our HQ in Bristol.", "mode.remote")]
    [InlineData("Working arrangement: remote, with occasional visits to the London office.", "mode.remote")]
    [InlineData("London (3 days a week)", "mode.hybrid")]
    [InlineData("Cambridge | Hybrid (1 day per week in the office)", "mode.hybrid")]
    [InlineData("You'll work two days a week from our Leeds office.", "mode.hybrid")]
    [InlineData("Hybrid working: 3 days on site.", "mode.hybrid")]
    [InlineData("This is a fully office-based role, 5 days a week in the office.", "mode.office")]
    [InlineData("The role is on site in Stevenage.", "mode.office")]
    public void The_working_pattern_is_read_from_the_advert(string line, string code) =>
        Assert.Contains(code, Codes("About the role", line));

    [Theory]
    [InlineData("Cambridge | Hybrid (1 day per week in the office)", "office-days.1")]
    [InlineData("Hybrid, 3 days a week in the office", "office-days.3")]
    [InlineData("London (2 days per week)", "office-days.2")]
    public void Office_days_are_kept_when_the_advert_gives_a_number(string line, string code) =>
        Assert.Contains(code, Codes(line));

    [Theory]
    [InlineData("We offer flexible working, including some work from home.")]   // a perk, not a remote role
    [InlineData("You'll support remote users and remote access tooling.")]
    [InlineData("Experience with hybrid cloud environments is useful.")]
    [InlineData("A solid grasp of hybrid/multi-cloud environments.")]
    public void Passing_mentions_dont_set_a_working_pattern(string line) =>
        Assert.DoesNotContain(Codes(line), c => c.StartsWith("mode."));

    [Theory]
    [InlineData("We're looking for a Senior Data Engineer to join the team.", "level.senior")]
    [InlineData("An exciting opportunity for a Junior Developer.", "level.junior")]
    [InlineData("Our graduate scheme starts in September.", "level.junior")]
    [InlineData("This is an entry-level position.", "level.junior")]
    [InlineData("We're hiring a mid-level QA engineer.", "level.mid")]
    [InlineData("Join us as Lead Software Engineer.", "level.lead")]
    [InlineData("You'll need 5+ years of commercial experience.", "level.senior")]
    [InlineData("At least 3 years' experience in a similar role.", "level.mid")]
    [InlineData("Around 1-4 years' commercial experience in data analysis.", "level.mid")]   // a range: its middle
    [InlineData("1 year of experience is enough.", "level.junior")]
    [InlineData("Two or more years of professional C++.", "level.mid")]
    [InlineData("At least five years' commercial software development experience.", "level.senior")]
    [InlineData("A minimum of 1.5 years of hands-on industry experience.", "level.junior")]
    [InlineData("Level: mid-senior (flexible depending on experience)", "level.mid")]
    [InlineData("Experience level: Senior", "level.senior")]
    public void The_level_is_read_from_how_the_advert_describes_the_role(string line, string code) =>
        Assert.Contains(code, Codes(line));

    [Theory]
    [InlineData("You'll mentor junior developers and support senior stakeholders.")]
    [InlineData("You will report to the Lead Engineer.")]
    [InlineData("Working closely with senior management.")]
    [InlineData("We're recruiting for an experienced data analyst.")]   // experienced could be mid or senior: not guessed
    [InlineData("Holiday rises to 26 days after 2 years of service.")]
    [InlineData("A bank with over 430 years of experience.")]
    public void Other_peoples_levels_dont_set_the_roles(string line) =>
        Assert.DoesNotContain(Codes(line), c => c.StartsWith("level."));

    [Fact]
    public void The_most_described_level_wins_over_years_of_experience()
    {
        var codes = Codes("We're looking for a Senior Developer.", "As a senior developer you will lead design.", "3+ years of experience.");

        Assert.Equal(["level.senior"], codes.Where(c => c.StartsWith("level.")));
    }

    [Fact]
    public void A_listing_uses_the_advert_only_where_its_title_and_snippet_say_nothing()
    {
        var silent = Listing("Data Analyst", location: "Cambridge", description: "Join our data team.");
        silent.TextSignals = "mode.hybrid,office-days.1,level.mid";
        var said = Listing("Data Analyst - Fully Remote", location: "Cambridge", description: "Join our data team.");
        said.TextSignals = "mode.office";

        Assert.Equal((WorkMode.Hybrid, 1), (WorkArrangements.Read(silent).Mode, WorkArrangements.Read(silent).OfficeDays));
        Assert.Equal(WorkMode.Remote, WorkArrangements.Read(said).Mode);   // the title says it: the advert text doesn't override
    }

    [Fact]
    public void A_role_without_a_level_in_its_title_takes_the_one_its_adverts_describe()
    {
        var a = Listing("Data Analyst");
        a.TextSignals = "level.senior";
        var b = Listing("Data Analyst", company: "Other Recruitment");
        b.TextSignals = "level.senior";
        var titled = Listing("Junior Data Analyst");
        titled.TextSignals = "level.senior";

        Assert.Equal(Seniority.Senior, Cluster(a, b).Seniority);
        Assert.Equal(Seniority.Junior, Cluster(titled).Seniority);   // the title wins
        Assert.Equal(Seniority.Unknown, Cluster(Listing("Data Analyst")).Seniority);
    }

    [Fact]
    public void The_codes_go_in_with_the_other_full_text_signals()
    {
        var listing = Listing("Data Analyst");

        AdvertText.Apply(listing, new AdvertDetails(null, null, null, null, "Hybrid, 2 days a week in the office. We're looking for a Senior Analyst."), Now);

        Assert.Equal(["level.senior", "mode.hybrid", "office-days.2"], AdvertText.Codes(listing.TextSignals).Order());
    }
}
