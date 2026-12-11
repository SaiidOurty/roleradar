using System.Text.Json;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Sources;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Problems that only show once a second job board (Adzuna) mirrors Reed's adverts.</summary>
public class MultiSourceTests
{
    private const string OtherAd =
        "A software house in the north is hiring an engineer to maintain WPF desktop tools and SQL reporting " +
        "for logistics customers, with on-call support and travel to client sites each month.";

    private const string ThirdAd =
        "Join a fintech payments team rebuilding card settlement services with event sourcing, Kafka and " +
        "Kubernetes, alongside product managers in a regulated environment with strong testing culture.";

    [Fact]
    public void An_advert_with_no_town_or_salary_does_not_chain_unrelated_roles()
    {
        // The bridge seen live: "Senior C# Developer, UK, salary not stated" matched every similar title.
        var listings = new[]
        {
            Listing("Senior C# Developer", "Bright Purple", location: "UK", min: null, max: null, description: CloudPlatformAd, source: JobSource.Adzuna),
            Listing("Senior C# Developer", "Eclectic Recruitment", location: "Cambridge", description: OtherAd),
            Listing("Senior C# Developer", "GCS", location: "Farringdon, Central London", min: 90_000, max: 100_000, description: ThirdAd, source: JobSource.Adzuna),
        };

        var clusters = DuplicateClusterer.Cluster(listings);

        Assert.Equal(3, clusters.Count);
    }

    [Fact]
    public void Matching_title_town_and_pay_still_groups_agencies()
    {
        var listings = new[]
        {
            Listing("Senior C# Developer", "Eclectic Recruitment", location: "Cambridge", description: OtherAd),
            Listing("Senior C# Developer", "Fraser & Co", location: "Cambridge", description: ThirdAd),
        };

        Assert.Single(DuplicateClusterer.Cluster(listings));
    }

    [Fact]
    public void A_mirror_picked_up_later_by_another_board_is_not_a_repost()
    {
        var reed = Listing(company: "Searchability", firstSeenDaysAgo: 20);
        var adzuna = Listing(company: "Searchability Ltd", firstSeenDaysAgo: 1, source: JobSource.Adzuna);

        var cluster = Assert.Single(DuplicateClusterer.Cluster([reed, adzuna]));

        Assert.Equal(0, cluster.RepostCount);
        Assert.Equal(1, cluster.DistinctAdverts);
    }

    [Fact]
    public void Reposting_on_the_same_board_still_counts()
    {
        var first = Listing(company: "Searchability", firstSeenDaysAgo: 30);
        var again = Listing(company: "Searchability", firstSeenDaysAgo: 2);

        var cluster = Assert.Single(DuplicateClusterer.Cluster([first, again]));

        Assert.Equal(1, cluster.RepostCount);
    }

    [Fact]
    public void Reed_agency_flag_is_applied_to_the_same_advertiser_on_other_boards()
    {
        var reed = Listing(company: "Spectrum IT Recruitment", poster: PosterType.Agency, location: "Leeds");
        var adzuna = Listing(company: "Spectrum IT", poster: PosterType.DirectEmployer, location: "Bristol",
            description: OtherAd, source: JobSource.Adzuna);

        MarketAnalyzer.ReconcilePosterTypes([reed, adzuna]);

        Assert.Equal(PosterType.Agency, adzuna.PosterType);
    }

    [Fact]
    public void Mirrored_adverts_do_not_count_as_duplicates_in_market_stats()
    {
        var listings = new[]
        {
            Listing(company: "Acme Recruitment"),
            Listing(company: "Acme Recruitment Ltd", source: JobSource.Adzuna),
            Listing("Junior Data Analyst", "Numbers Co", PosterType.DirectEmployer, description: OtherAd),
        };

        var stats = MarketAnalyzer.Analyze(listings, Now).Stats;

        Assert.Equal(3, stats.TotalListings);
        Assert.Equal(2, stats.UniqueRoles);
        Assert.Equal(0, stats.DuplicateShare);
    }

    [Theory]
    [InlineData("contract", 104_000, 400)]
    [InlineData("contract", 108_160, 416)]
    [InlineData("contract", 75_500, 75_500)]   // not a whole day rate: left alone
    [InlineData("permanent", 104_000, 104_000)]
    public void Adzuna_contract_pay_is_turned_back_into_a_day_rate(string contractType, decimal yearly, decimal expected)
    {
        var json = $$"""
            {"results":[{"id":"1","title":"C# Developer","company":{"display_name":"GCS"},
              "location":{"display_name":"London"},"salary_min":{{yearly}},"salary_max":{{yearly}},
              "salary_is_predicted":"0","contract_type":"{{contractType}}","description":"x","redirect_url":"https://example.test"}]}
            """;

        var listing = Assert.Single(AdzunaJobSource.Parse(JsonDocument.Parse(json).RootElement));

        Assert.Equal(expected, listing.SalaryMin);
        Assert.Equal(expected, listing.SalaryMax);
    }

    [Theory]
    [InlineData("Spectrum IT Recruitment", "spectrum it")]
    [InlineData("Opus Recruitment Solutions Ltd", "opus")]
    [InlineData("Michael Page Technology", "michael page")]
    [InlineData("Recruitment Ltd", "recruitment")]
    public void Advertiser_name_variants_share_a_key(string name, string expected) =>
        Assert.Equal(expected, Text.PosterKey(name));
}
