using RoleRadar.Core;
using RoleRadar.Web.Components.Shared;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #164 (Feature 3): a remote role shows as "Remote (UK)", not under the city its agency happens to sit in (live examples:
/// a "Fully Remote" QA tester shown in Halton, a "Remote" data migration engineer shown in Birmingham). The city stays as
/// secondary detail.
/// </summary>
public class RemotePlaceTests
{
    private static readonly RoleView FullyRemote = Role(
        Listing("Software QA Tester - Fully Remote", location: "Halton"),
        Listing("Software QA Tester - Fully Remote", company: "Other Recruitment", location: "Glasgow"));

    private static readonly RoleView InOffice = Role(Listing("Data Analyst", location: "Cambridge", description: "Office-based in Cambridge."));

    [Fact]
    public void A_remote_role_shows_remote_uk_on_the_card_and_role_page_whatever_its_advertised_city()
    {
        Assert.Equal(WorkMode.Remote, FullyRemote.Cluster.Arrangement.Mode);
        Assert.Equal("Remote (UK)", UiFormat.PlaceLine(FullyRemote, measured: false, null));
        Assert.Equal("Remote (UK)", UiFormat.PlaceLine(FullyRemote, measured: true, null));
        Assert.Equal("Remote (UK)", UiFormat.Places(FullyRemote));
    }

    [Fact]
    public void The_advertised_cities_stay_as_secondary_detail()
    {
        Assert.Equal("Advertised under Halton, Glasgow", UiFormat.AdvertisedUnder(FullyRemote));
        Assert.Equal("Remote within the UK. Advertised under Halton, Glasgow", UiFormat.PlaceTitle(FullyRemote, measured: false, null));
        Assert.Null(UiFormat.AdvertisedUnder(Role(Listing("QA Tester - Remote", location: "Remote"))));   // no city to mention
        Assert.Null(UiFormat.AdvertisedUnder(InOffice));
    }

    [Fact]
    public void Many_cities_are_cut_to_a_few()
    {
        var role = Role(new[] { "Leeds", "York", "Hull", "Bradford", "Wakefield", "Halifax" }
            .Select((place, i) => Listing("QA Tester - Fully Remote", company: $"Agency {i}", location: place)).ToArray());

        Assert.Equal("Advertised under Leeds, York, Hull, Bradford +2", UiFormat.AdvertisedUnder(role));
    }

    [Fact]
    public void Roles_that_arent_remote_keep_their_place()
    {
        Assert.Equal("Cambridge", UiFormat.PlaceLine(InOffice, measured: false, null));
        Assert.Equal("Cambridge", UiFormat.Places(InOffice));
    }
}
