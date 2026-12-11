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
}
