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
    [InlineData(".NET Developer", "Noir", 24)]        // posted another day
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
        // The key is exact (advertiser, title, day), so A~B and B~C can't pull in a C that differs from A: no 393-role chains.
        var roles = Enumerable.Range(0, 5).Select(i => Copy($"Town {i}", daysAgo: 25 + i % 2)).ToList();

        var entries = AdvertCopies.Collapse(roles);

        Assert.Equal(2, entries.Count);
        Assert.Equal(5, entries.Sum(e => 1 + e.Copies.Count));
    }

    [Fact]
    public void An_empty_advertiser_never_groups() =>
        Assert.Equal(2, AdvertCopies.Collapse([Copy("Bath", company: ""), Copy("Bristol", company: "")]).Count);

    [Fact]
    public void The_fold_says_who_posted_it_and_in_how_many_more_places()
    {
        var entry = AdvertCopies.Collapse([Copy("Bath"), Copy("Bristol"), Copy("Worthing")])[0];

        Assert.Equal("Noir posted this the same day in 2 more places", UiFormat.CopiesSummary(entry));
        Assert.Equal(3, entry.Roles);
    }
}
