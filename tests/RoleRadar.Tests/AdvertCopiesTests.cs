using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #166: one advertiser posting the same job title in many towns on the same day (Noir's ".NET Developer" in 45 places
/// on 30 Nov) shows as one entry on the role list, with the other places under it. The roles themselves aren't merged:
/// each keeps its own page, score and pay, so a wrong grouping only costs a click, never data.
/// </summary>
public class AdvertCopiesTests
{
    private static RoleView Copy(string location, string title = ".NET Developer", string company = "Noir", int daysAgo = 25) =>
        Role(Listing(title: title, company: company, location: location, firstSeenDaysAgo: daysAgo));

    [Fact]
    public void Same_advertiser_title_and_day_in_different_places_is_one_entry_led_by_the_first_in_the_list()
    {
        var bath = Copy("Bath");
        var bristol = Copy("Bristol");
        var other = Copy("Leeds", title: "Data Engineer");
        var worthing = Copy("Worthing");

        var entries = AdvertCopies.Collapse([bath, other, bristol, worthing]);

        Assert.Equal([bath, other], entries.Select(e => e.Lead));   // the group sits where its first role was
        Assert.Equal([bristol, worthing], entries[0].Copies);
        Assert.Empty(entries[1].Copies);
    }

    [Fact]
    public void Title_wording_and_advertiser_spelling_follow_the_clusterer()
    {
        // Same tokens in another order and case; the advertiser with a "Ltd" the clusterer already ignores.
        var a = Copy("Bath", title: "Developer (.NET)", company: "Noir Ltd");
        var b = Copy("Bristol", title: ".net developer", company: "Noir");

        Assert.Single(AdvertCopies.Collapse([a, b]));
    }

    [Theory]
    [InlineData("Java Developer", "Noir", 25)]        // another job
    [InlineData(".NET Developer", "Other Agency", 25)] // another advertiser
    [InlineData(".NET Developer", "Noir", 40)]        // posted over two weeks apart
    public void Anything_else_stays_its_own_entry(string title, string company, int daysAgo) =>
        Assert.Equal(2, AdvertCopies.Collapse([Copy("Bath"), Copy("Bristol", title, company, daysAgo)]).Count);

    [Fact]
    public void Roles_in_the_same_place_are_not_copies()
    {
        // Two roles the clusterer kept apart in one town are different jobs (different pay or seniority), not a spread.
        Assert.Equal(2, AdvertCopies.Collapse([Copy("Bath"), Copy("Bath")]).Count);
    }

    [Fact]
    public void Groups_never_chain()
    {
        // A copy joins only within 14 days of its group's first role, so A~B and B~C can't pull in a C 20 days from A.
        var roles = new[] { 0, 10, 20, 30 }.Select(d => Copy($"Town {d}", daysAgo: 40 - d)).ToList();

        var entries = AdvertCopies.Collapse(roles);

        Assert.Equal(2, entries.Count);
        Assert.Equal([1, 1], entries.Select(e => e.Copies.Count));
    }

    [Fact]
    public void Noir_copies_posted_over_two_weeks_with_the_town_in_the_title_are_one_entry()
    {
        // Round 3, PR 03: 55 Noir ".NET Developer" adverts on 30 Nov, the rest across 1-16 Dec, some titled with the town.
        var first = Copy("Colchester", title: ".NET Developer - Colchester", daysAgo: 26);
        var later = Copy("Ipswich", title: ".NET Developer (Ipswich)", daysAgo: 16);
        var plain = Copy("Norwich", daysAgo: 20);

        var entries = AdvertCopies.Collapse([first, later, plain]);

        Assert.Single(entries);
        Assert.Equal(3, entries[0].Roles);
    }

    [Theory]
    [InlineData(".NET Developer - Colchester", "Colchester", ".NET Developer")]
    [InlineData(".NET Developer (Colchester)", "Colchester, Essex", ".NET Developer")]
    [InlineData("Data Analyst - Leicestershire", "Leicester", "Data Analyst")]       // a county
    [InlineData(".NET Developer - Hybrid", "Bath", ".NET Developer")]                 // not a place, but says nothing about the job
    [InlineData(".NET Developer - Azure", "Bath", ".NET Developer - Azure")]          // part of the job: kept
    [InlineData("Developer (C#)", "Bath", "Developer (C#)")]
    [InlineData("Full-Stack Developer", "Bath", "Full-Stack Developer")]
    [InlineData(".NET Developer - London", "Farringdon, London", ".NET Developer")]
    public void A_trailing_place_comes_off_the_title(string title, string location, string expected) =>
        Assert.Equal(expected, UkPlace.TitleWithoutPlace(title, location));

    [Theory]
    [InlineData("leicestershire", "leicester")]
    [InlineData("nottinghamshire", "nottingham")]
    [InlineData("yorkshire", "york")]
    [InlineData("cheshire", "chester")]
    [InlineData("hampshire", "hampshire")]   // not named after a town
    [InlineData("leeds", "leeds")]
    public void A_county_is_read_as_its_county_town(string word, string expected) =>
        Assert.Equal(expected, UkPlace.CountyAsTown(word));

    [Fact]
    public void Insights_count_one_advertisers_copies_of_a_job_once()
    {
        var noir = Enumerable.Range(0, 5).Select(i => Copy($"Town {i}")).ToList();
        var other = Copy("Leeds", title: "Senior C# Developer", company: "Contoso");

        var row = Assert.Single(Insights.ByCategory([.. noir, other]));

        Assert.Equal(2, row.Roles);
        var report = Insights.Advertisers([.. noir, other]).Single(a => a.Name == "Noir");
        Assert.Equal((5, 1), (report.Roles, report.Jobs));
    }

    [Fact]
    public void An_empty_advertiser_never_groups() =>
        Assert.Equal(2, AdvertCopies.Collapse([Copy("Bath", company: ""), Copy("Bristol", company: "")]).Count);

    [Fact]
    public void The_fold_says_who_posted_it_and_in_how_many_more_places()
    {
        var entry = AdvertCopies.Collapse([Copy("Bath"), Copy("Bristol"), Copy("Worthing")])[0];

        Assert.Equal("Noir also posted this in 2 more places", UiFormat.CopiesSummary(entry));
        Assert.Equal(3, entry.Roles);
    }
}
