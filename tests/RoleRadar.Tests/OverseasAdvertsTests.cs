using RoleRadar.Core;
using RoleRadar.Infrastructure.Places;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #83: adverts for jobs outside the UK are left out of the analysis (kept stored). An advert is overseas when its place
/// names another country or a reviewed overseas place; a name that is also a UK place needs backing from the title or
/// from the same advertiser's adverts for the same job. A title alone never moves a UK-placed advert abroad.
/// </summary>
public class OverseasAdvertsTests
{
    private static readonly OverseasAdverts Rules = new(
    [
        new("Sydney", "Australia", AlsoUk: false, "test"),
        new("Neuchatel", "Switzerland", AlsoUk: false, "test"),
        new("County Galway", "Ireland", AlsoUk: false, "test"),
        new("Newington", "Australia", AlsoUk: true, "test"),
        new("Wentworth", "Australia", AlsoUk: true, "test"),
    ]);

    private static JobListing Advert(string location, string title = "Cyber Security Specialist", string company = "Gedu") =>
        Listing(location: location, title: title, company: company);

    private static bool IsOverseas(params JobListing[] adverts) => Rules.Split(adverts).Overseas.Contains(adverts[0]);

    [Theory]
    [InlineData("Switzerland")]
    [InlineData("Zurich, Switzerland")]
    [InlineData("USA")]
    [InlineData("United States")]
    [InlineData("France")]
    [InlineData("Dublin, Ireland")]
    [InlineData("Neuchatel")]
    [InlineData("County Galway")]
    [InlineData("Sydney, New South Wales")]
    public void A_place_naming_another_country_or_a_reviewed_overseas_place_is_overseas(string location) =>
        Assert.True(IsOverseas(Advert(location)));

    [Theory]
    [InlineData("London")]
    [InlineData("Belfast")]          // Northern Ireland is the UK
    [InlineData("Remote")]
    [InlineData("Newcastle Upon Tyne")]
    [InlineData("")]
    public void A_uk_place_stays(string location) => Assert.False(IsOverseas(Advert(location)));

    [Fact]
    public void A_name_that_is_also_a_uk_place_needs_backing()
    {
        Assert.False(IsOverseas(Advert("Newington")));                                              // alone: the UK one
        Assert.True(IsOverseas(Advert("Newington", title: "Cyber Security Specialist - Sydney")));  // its title says abroad
        Assert.True(IsOverseas(Advert("Newington", title: "Engineer, Australia")));                 // or names the country
        Assert.True(IsOverseas(Advert("Wentworth"), Advert("Sydney")));                           // the same advertiser's same job is in Sydney
        Assert.False(IsOverseas(Advert("Wentworth"), Advert("Sydney", company: "Other Recruitment")));   // another advertiser's isn't backing
        Assert.False(IsOverseas(Advert("Wentworth"), Advert("Sydney", title: "Data Analyst")));          // nor another job
    }

    [Theory]
    [InlineData("AI Engineer - Healthcare Desk - London/Dubai")]
    [InlineData("Core C++ Developer - NYC, London or Singapore")]
    [InlineData("C++ Developer - Amsterdam / London")]
    public void A_title_never_moves_a_uk_placed_advert_abroad(string title) =>
        Assert.False(IsOverseas(Advert("London", title: title)));

    [Fact]
    public void An_overseas_advert_leaves_its_role_without_taking_the_uk_adverts_with_it()
    {
        var uk = Advert("Leeds", title: "Java Developer", company: "Hays");
        var abroad = Advert("County Galway", title: "Java Developer", company: "Hays");

        var split = Rules.Split([uk, abroad]);

        Assert.Equal([uk], split.Uk);
        Assert.Equal([abroad], split.Overseas);
    }

    [Fact]
    public void The_reviewed_file_loads_with_a_country_and_evidence_for_every_name()
    {
        var places = OverseasPlacesData.Load().Places;

        Assert.All(places, p => Assert.False(string.IsNullOrWhiteSpace(p.Country) || string.IsNullOrWhiteSpace(p.Evidence), p.Name));
        Assert.Equal(places.Count, places.Select(p => PlaceLocator.Key(p.Name)).Distinct().Count());
        Assert.Contains(places, p => p is { Name: "Newington", AlsoUk: true });
        Assert.Contains(places, p => p is { Name: "Dublin", AlsoUk: false });
    }

    [Fact]
    public void The_reviewed_file_catches_the_live_overseas_roles_measured_on_19_december()
    {
        var rules = OverseasPlacesData.Load();
        string[] measured = ["Sydney", "Burwood", "Rookwood", "Belfield", "Rhode", "Liberty Hill", "Black Point", "Neuchatel", "Switzerland", "USA",
            "Dublin", "County Galway", "Galway", "Thessaloniki", "Zurich", "Arnhem", "France", "District of Columbia"];
        var gedu = measured.Take(7).Concat(["Newington", "Wentworth"]).Select(p => Advert(p)).ToList();
        var others = measured.Skip(7).Select(p => Advert(p, title: "Engineer", company: "Agency " + p)).ToList();

        var split = rules.Split([.. gedu, .. others]);

        Assert.Empty(split.Uk);
        Assert.Equal(gedu.Count + others.Count, split.Overseas.Count);
    }
}

public class OverseasTitleTests
{
    [Fact]
    public void Northern_ireland_in_a_title_is_the_uk()
    {
        var rules = new OverseasAdverts([new("Newington", "Australia", AlsoUk: true, "test")]);
        var advert = Listing(location: "Newington", title: "Security Engineer - Northern Ireland");

        Assert.Empty(rules.Split([advert]).Overseas);
    }
}
