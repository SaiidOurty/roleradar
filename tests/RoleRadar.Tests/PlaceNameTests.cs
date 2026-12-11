using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class PlaceNameTests
{
    // Spellings seen in live Reed adverts.
    [Theory]
    [InlineData("London", "London")]
    [InlineData("London, UK", "London")]
    [InlineData("City of London", "London")]
    [InlineData("Central London", "London")]
    [InlineData("South West London", "London")]
    [InlineData("Farringdon, Central London", "London")]
    [InlineData("The City, Central London", "London")]
    [InlineData("Manchester, Greater Manchester", "Manchester")]
    [InlineData("Greater Manchester", "Manchester")]
    [InlineData("Glasgow City", "Glasgow")]
    [InlineData("City of Edinburgh", "Edinburgh")]
    [InlineData("Leeds, West Yorkshire", "Leeds")]
    [InlineData("Cambridge, Cambridgeshire", "Cambridge")]
    [InlineData("Newcastle Upon Tyne, Tyne & Wear", "Newcastle Upon Tyne")]
    [InlineData("Bristol, South West England", "Bristol")]
    [InlineData("Belfast, Northern Ireland", "Belfast")]
    [InlineData("Ocean Village, Southampton", "Southampton")]
    [InlineData("Kings Hill, West Malling", "West Malling")]
    [InlineData("Westminster", "London")]
    [InlineData("Islington", "London")]
    [InlineData("Canary Wharf, London", "London")]
    [InlineData("Richmond, North Yorkshire", "Richmond")]
    [InlineData("Bournemouth, Christchurch and Poole", "Bournemouth")]
    [InlineData("West Midlands (Region)", "West Midlands")]
    [InlineData("Derry City and Strabane", "Derry City and Strabane")]
    public void Places_are_named_one_way(string raw, string expected) => Assert.Equal(expected, UkPlace.Name(raw));

    [Theory]
    [InlineData("UK")]
    [InlineData("United Kingdom")]
    [InlineData("")]
    [InlineData(null)]
    public void A_country_is_not_a_place(string? raw) => Assert.Null(UkPlace.Name(raw));

    [Fact]
    public void London_spellings_are_one_location_not_several()
    {
        var role = new RoleCluster
        {
            Key = "k",
            Listings = [Listing(location: "London"), Listing(location: "London, UK"), Listing(location: "City of London")],
        };
        Assert.Equal(["London"], role.Locations);
    }
}
