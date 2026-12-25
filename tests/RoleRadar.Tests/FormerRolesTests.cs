using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>
/// #112: a link naming an advert that's no longer analysed (abroad, or from a job board switched off) opens the role
/// holding its former clustermates: the same advertiser's adverts with the same title.
/// </summary>
public class FormerRolesTests
{
    private static MarketSnapshot Snapshot(IReadOnlyList<JobListing> excluded, params RoleView[] roles) =>
        new MarketSnapshot(Now, new MarketStats(0, 0, 0, 0, 0, 0, 0), roles, new Dictionary<string, MarketStats>())
            { FormerRoles = FormerRoles.Map(excluded, roles) };

    [Fact]
    public void An_excluded_adverts_link_opens_the_role_holding_its_clustermates()
    {
        // Seen 21 Dec: ".NET Software Engineer" held a USA advert and an Abingdon one; the USA one was left out.
        var usa = Listing(title: ".NET Software Engineer", company: "Acme", location: "USA", externalId: "57628816");
        var abingdon = Role(Listing(title: ".NET Software Engineer", company: "Acme", location: "Abingdon", externalId: "57681029"));
        var snapshot = Snapshot([usa], abingdon, Role(Listing(title: "Data Engineer", company: "Acme")));

        Assert.Same(abingdon, snapshot.Find(RoleCluster.KeyOf(usa)));
        Assert.True(snapshot.FoundThroughExcludedAdvert(RoleCluster.KeyOf(usa)));
        Assert.False(snapshot.FoundThroughExcludedAdvert(abingdon.Cluster.Key));
    }

    [Fact]
    public void With_several_candidates_the_role_sharing_most_adverts_wins()
    {
        var gone = Listing(title: "Java Developer", company: "Acme", location: "Paris");
        var one = Role(Listing(title: "Java Developer", company: "Acme", location: "Leeds"));
        var two = Role(Cluster(Listing(title: "Java Developer", company: "Acme", location: "York"),
                               Listing(title: "Java Developer", company: "Acme Ltd", location: "York")));

        Assert.Same(two, Snapshot([gone], one, two).Find(RoleCluster.KeyOf(gone)));
    }

    [Fact]
    public void With_no_such_role_the_link_still_finds_nothing()
    {
        var gone = Listing(title: "Rust Developer", company: "Acme", location: "Berlin");

        var snapshot = Snapshot([gone], Role(Listing(title: "Rust Developer", company: "Other")));

        Assert.Null(snapshot.Find(RoleCluster.KeyOf(gone)));
        Assert.False(snapshot.FoundThroughExcludedAdvert(RoleCluster.KeyOf(gone)));
    }

    [Fact]
    public void A_role_that_holds_the_key_itself_always_wins()
    {
        var advert = Listing(title: "Go Developer", company: "Acme");
        var holder = Role(advert);

        Assert.Same(holder, Snapshot([advert], holder).Find(advert.SourceKey));
    }
}
