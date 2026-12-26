using System.Text.Json;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Sources;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// Fix prompt round 2, PR 2: wording live adverts used on 25 Dec 2026 that the full-advert readers (#162, #163) missed,
/// and where each fact came from. The lines are short phrases from the named adverts or paraphrases of them.
/// </summary>
public class AdvertFactsRound2Tests
{
    private static IReadOnlyList<string> Codes(params string[] lines) => ArrangementText.Codes(string.Join('\n', lines)).ToList();

    [Theory]
    [InlineData("2 days per week in our central Milton Keynes office", "office-days.2")]   // reed-57567754: three words before "office"
    [InlineData("You'll need to be on site 3 days a week to support product testing.", "office-days.3")]
    [InlineData("Senior DevOps Engineer | 6 Month contract | 1 Day per week to Heathrow", "office-days.1")]
    public void Office_days_are_read_however_the_advert_words_them(string line, string code)
    {
        var codes = Codes(line);
        Assert.Contains("mode.hybrid", codes);
        Assert.Contains(code, codes);
    }

    [Theory]
    [InlineData("£500 p/d, Outside IR35, UK Remote, 6m initial length", "mode.remote")]
    [InlineData("Location: Remote, UK", "mode.remote")]
    [InlineData("C# DEVELOPER SALARY: Up to £160,000 LOCATION: City of London 5 DAYS IN OFFICE", "mode.office")]
    [InlineData("This is a full-time, permanent position that will be based on-site 5 days per week.", "mode.office")]
    [InlineData("Engineer South Wales | 12-month contract | Inside IR35 | On-site | Rate DOE", "mode.office")]
    public void The_working_pattern_is_read_from_wording_the_first_reader_missed(string line, string code) =>
        Assert.Contains(code, Codes("About the role", line));

    [Theory]
    [InlineData("You will travel 2 days per week to help the team settle in.")]   // not office days
    [InlineData("Contract work, 3 days per week to start with.")]
    public void Days_a_week_without_a_place_arent_office_days(string line) =>
        Assert.DoesNotContain(Codes(line), c => c.StartsWith(ArrangementText.OfficeDaysPrefix, StringComparison.Ordinal));

    [Fact]
    public void A_senior_hands_on_role_is_senior() =>
        Assert.Contains("level.senior", Codes("This is a senior, hands-on role across data governance and data quality."));

    [Fact]
    public void An_advert_with_nothing_about_its_level_or_working_pattern_stays_unknown()
    {
        // Half the misses in a sample of live adverts say neither: they stay Unknown rather than being guessed.
        var codes = Codes("We are looking for an experienced Infrastructure Engineer to join our client in early 2027.");

        Assert.DoesNotContain(codes, c => c.StartsWith(ArrangementText.ModePrefix, StringComparison.Ordinal));
        Assert.DoesNotContain(codes, c => c.StartsWith(ArrangementText.LevelPrefix, StringComparison.Ordinal));
    }

    private static JobListing Read(string html, string title = "QA Engineer")
    {
        var json = JsonSerializer.Serialize(new { jobTitle = title, jobDescription = html });
        var listing = Listing(title, "Connells Group HQ", PosterType.DirectEmployer, "Milton Keynes", description: "QA Engineer, Milton Keynes");
        AdvertText.Apply(listing, ReedJobSource.ParseDetails(JsonDocument.Parse(json).RootElement)!, Now);
        return listing;
    }

    [Fact]
    public void A_qa_advert_with_essential_and_desirable_sections_gets_both_and_its_office_days()
    {
        // Shaped like reed-57567754: its sections and its "2 days per week in our central Milton Keynes office".
        var listing = Read(
            "<p>We offer hybrid working with 2 days per week in our central Milton Keynes office.</p>" +
            "<p><strong>Essential Skills and Experience</strong></p>" +
            "<ul><li>TypeScript test automation</li><li>API testing with Postman</li><li>Playwright</li>" +
            "<li>Gherkin / Cucumber scenarios</li><li>Git</li></ul>" +
            "<p><strong>Desirable Skills and Experience</strong></p><ul><li>C#</li><li>CI/CD pipelines</li></ul>");

        var skills = SkillNeeds.For(Cluster(listing));
        Assert.Equal(["API testing", "BDD / Cucumber", "Git", "Playwright", "TypeScript"], skills.Essential.Order());
        Assert.Equal(["C#", "CI/CD"], skills.NiceToHave.Order());
        Assert.Equal(new WorkArrangement(WorkMode.Hybrid, 2, false, Ir35.Unknown), WorkArrangements.Read(listing));
    }

    [Fact]
    public void Facts_say_whether_they_came_from_the_listing_or_the_full_advert()
    {
        var fromAdvert = Read("<p>Hybrid, 2 days per week in our central Milton Keynes office.</p>" +
                              "<p>Essential:</p><ul><li>C#</li></ul><p>This is a senior, hands-on role.</p>", "QA Engineer");
        var fromTitle = Listing("Senior QA Engineer - Remote");
        var notRead = Listing("QA Engineer");

        Assert.Equal(new RoleFactSources(FactSource.Advert, FactSource.Advert, FactSource.Advert), RoleFactSources.For(Cluster(fromAdvert)));
        Assert.Equal(new RoleFactSources(FactSource.Listing, FactSource.Listing, FactSource.NotRead), RoleFactSources.For(Cluster(fromTitle)));
        Assert.Equal(FactSource.Unknown, RoleFactSources.For(Cluster(notRead)).Seniority);
    }

    [Fact]
    public void An_advert_read_that_names_no_known_skill_says_so()
    {
        var listing = Read("<p>Join our friendly team in Milton Keynes.</p>");

        Assert.Equal(FactSource.NoneFound, RoleFactSources.For(Cluster(listing)).Skills);
    }
}
