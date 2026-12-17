using System.Text.Json;
using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class ApplicationsTests
{
    private static RoleCluster Cluster(string key, params JobListing[] listings) => new() { Key = key, Listings = listings };

    [Fact]
    public void Recording_an_application_keeps_every_advert_and_who_it_went_through()
    {
        var a = Listing(company: "Acme Recruitment");
        var b = Listing(company: "Bluefin Recruitment");
        var role = Cluster("reed-1", a, b, a);

        var applied = Applications.Record(role, "  Acme Recruitment ", Now);

        Assert.Equal("reed-1", applied.Key);
        Assert.Equal([a.SourceKey, b.SourceKey], applied.Adverts);
        Assert.Equal("Acme Recruitment", applied.Via);
        Assert.Null(Applications.Record(role, " ", Now).Via);
    }

    [Fact]
    public void Adverts_that_join_the_role_after_applying_are_flagged_as_new()
    {
        var acme = Listing(company: "Acme Recruitment", firstSeenDaysAgo: 10);
        var applied = Applications.Record(Cluster("reed-1", acme), "Acme Recruitment", Now.AddDays(-9));

        var later = Cluster("reed-1", acme,
            Listing(company: "Bluefin Recruitment", firstSeenDaysAgo: 2),
            Listing(company: "Bluefin Recruitment", firstSeenDaysAgo: 1),
            Listing(company: "Cobalt Recruitment", firstSeenDaysAgo: 1));

        var match = Applications.Match(later, [applied]);

        Assert.NotNull(match);
        Assert.Equal(3, match.NewAdverts.Count);
        Assert.Equal(["Bluefin Recruitment", "Cobalt Recruitment"], match.NewAdvertisers);
    }

    [Fact]
    public void An_application_follows_its_role_when_the_role_key_changes()
    {
        var acme = Listing(company: "Acme Recruitment");
        var applied = Applications.Record(Cluster("reed-5", acme), null, Now);

        // An older advert for the same job turns up and becomes the role's first, changing its key.
        var rekeyed = Cluster("adzuna-9", Listing(company: "Bluefin Recruitment", source: JobSource.Adzuna, firstSeenDaysAgo: 20), acme);

        var match = Applications.Match(rekeyed, [applied]);

        Assert.NotNull(match);
        Assert.Single(match.NewAdverts);
        Assert.Null(Applications.Match(Cluster("reed-77", Listing()), [applied]));
    }

    [Fact]
    public void Acknowledging_clears_the_new_advert_warning()
    {
        var acme = Listing(company: "Acme Recruitment");
        var applied = Applications.Record(Cluster("reed-1", acme), null, Now);
        var later = Cluster("reed-1", acme, Listing(company: "Bluefin Recruitment"));

        var seen = Applications.Acknowledge(applied, later);

        Assert.Empty(Applications.Match(later, [seen])!.NewAdverts);
        Assert.Equal(applied.AppliedAt, seen.AppliedAt);
    }

    [Fact]
    public void Applications_round_trip_through_the_browser_json_format()
    {
        var applied = Applications.Record(Cluster("reed-1", Listing(), Listing()), "Noir", Now);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var back = JsonSerializer.Deserialize<List<AppliedRole>>(JsonSerializer.Serialize(new List<AppliedRole> { applied }, options), options)!.Single();

        Assert.Equal(applied.Key, back.Key);
        Assert.Equal(applied.Adverts, back.Adverts);
        Assert.Equal(applied.Via, back.Via);
        Assert.Equal(applied.AppliedAt, back.AppliedAt);
    }

    [Fact]
    public void An_application_still_resolves_after_its_roles_first_advert_is_dropped()
    {
        var adzuna = Listing(source: JobSource.Adzuna, firstSeenDaysAgo: 20);
        var reed = Listing(firstSeenDaysAgo: 10);
        var before = DuplicateClusterer.Cluster([adzuna, reed]).Single();
        var applied = Applications.Record(before, null, Now);
        Assert.Equal(RoleCluster.KeyOf(adzuna), applied.Key);

        var after = Role(DuplicateClusterer.Cluster([reed]).Single());

        Assert.Same(after, Applications.FindRole([after], applied));
        Assert.NotNull(Applications.Match(after.Cluster, [applied]));
    }

    [Fact]
    public void After_a_role_splits_its_application_resolves_to_the_part_holding_the_advert_its_key_names()
    {
        var first = Listing(firstSeenDaysAgo: 30);
        var others = Enumerable.Range(0, 3).Select(_ => Listing(firstSeenDaysAgo: 5)).ToArray();
        var applied = Applications.Record(Cluster(RoleCluster.KeyOf(first), [first, .. others]), null, Now);
        var withFirst = Role(Cluster(RoleCluster.KeyOf(first), first));
        var splitOff = Role(Cluster(RoleCluster.KeyOf(others[0]), others));   // shares more adverts, but not the key's

        Assert.Same(withFirst, Applications.FindRole([splitOff, withFirst], applied));
    }

    [Fact]
    public void Without_the_keys_advert_an_application_resolves_to_the_role_sharing_most_of_its_adverts()
    {
        var gone = Listing(source: JobSource.Adzuna);
        var adverts = Enumerable.Range(0, 3).Select(_ => Listing()).ToArray();
        var applied = Applications.Record(Cluster(RoleCluster.KeyOf(gone), [gone, .. adverts]), null, Now);
        var small = Role(Cluster("reed-x", adverts[0]));
        var large = Role(Cluster("reed-y", adverts[1], adverts[2]));

        Assert.Same(large, Applications.FindRole([small, large], applied));
    }

    [Fact]
    public void A_role_link_with_an_old_key_finds_the_role_now_holding_that_advert()
    {
        var older = Listing(source: JobSource.Adzuna, firstSeenDaysAgo: 20);
        var reed = Listing(firstSeenDaysAgo: 10);
        var snapshot = MarketAnalyzer.Analyze([reed], Now);

        Assert.Equal(RoleCluster.KeyOf(reed), snapshot.Find(RoleCluster.KeyOf(reed))?.Cluster.Key);
        Assert.Null(snapshot.Find(RoleCluster.KeyOf(older)));
        var merged = MarketAnalyzer.Analyze([older, reed], Now);
        Assert.Equal(RoleCluster.KeyOf(older), merged.Find(RoleCluster.KeyOf(reed))?.Cluster.Key);
    }
}
