using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class ClusteringTests
{
    [Fact]
    public void Same_role_posted_by_three_agencies_becomes_one_cluster()
    {
        var listings = new[]
        {
            Listing("Senior .NET Developer", "Acme Recruitment"),
            Listing("Senior C# Developer - Hybrid", "Bright Talent"),
            Listing("Senior .NET Software Engineer", "Core Resourcing"),
        };

        var clusters = DuplicateClusterer.Cluster(listings);

        var cluster = Assert.Single(clusters);
        Assert.Equal(3, cluster.AgencyPosterCount);
    }

    [Fact]
    public void Different_roles_stay_separate()
    {
        var listings = new[]
        {
            Listing("Senior .NET Developer"),
            Listing("Junior Data Analyst", description: "Build Power BI dashboards and Excel reports for finance."),
            Listing("Senior .NET Developer", location: "Glasgow", min: 40_000, max: 45_000,
                description: "Maintain a legacy WinForms insurance system with VB.NET and SQL."),
        };

        Assert.Equal(3, DuplicateClusterer.Cluster(listings).Count);
    }

    [Fact]
    public void Two_different_direct_employers_are_never_the_same_role()
    {
        var listings = new[]
        {
            Listing("C# Developer", "Margie's Travel", PosterType.DirectEmployer, "Leeds", 42_000, 50_000, "Booking engine work."),
            Listing(".NET Developer", "Tailspin Logistics", PosterType.DirectEmployer, "Leeds", 45_000, 55_000, "Route planning APIs."),
        };
        Assert.Equal(2, DuplicateClusterer.Cluster(listings).Count);
    }

    [Fact]
    public void Remote_does_not_match_a_named_city_on_title_and_salary_alone()
    {
        var listings = new[]
        {
            Listing(".NET Developer", "Acme Recruitment", location: "Remote", description: "Booking engine integrations."),
            Listing(".NET Developer", "Bright Talent", location: "Milton Keynes", description: "Route-planning APIs."),
        };
        Assert.Equal(2, DuplicateClusterer.Cluster(listings).Count);
    }

    [Fact]
    public void Junior_and_senior_versions_of_a_title_are_not_merged()
    {
        var listings = new[] { Listing("Junior .NET Developer"), Listing("Senior .NET Developer") };
        Assert.Equal(2, DuplicateClusterer.Cluster(listings).Count);
    }

    [Fact]
    public void Clustering_is_transitive()
    {
        // A~B on description, B~C on title+salary+location: all three are one role.
        var a = Listing("Senior .NET Developer", "Acme Recruitment");
        var b = Listing("Senior .NET Developer", "Bright Talent");
        var c = Listing("Senior .NET Dev", "Core Resourcing", description: "Completely different wording here.");
        Assert.Single(DuplicateClusterer.Cluster([a, b, c]));
    }

    [Fact]
    public void Same_poster_reposting_the_same_title_counts_as_a_repost()
    {
        var listings = new[]
        {
            Listing("Senior .NET Developer", "Acme Recruitment", firstSeenDaysAgo: 30),
            Listing("Senior .NET Developer", "Acme Recruitment", firstSeenDaysAgo: 15),
            Listing("Senior .NET Developer", "Acme Recruitment", firstSeenDaysAgo: 1),
        };

        var cluster = Assert.Single(DuplicateClusterer.Cluster(listings));
        Assert.Equal(2, cluster.RepostCount);
    }

    [Fact]
    public void Cluster_key_is_stable_and_uses_the_earliest_listing()
    {
        var older = Listing(externalId: "older", firstSeenDaysAgo: 10);
        var newer = Listing(externalId: "newer", firstSeenDaysAgo: 2);
        Assert.Equal("reed-older", DuplicateClusterer.Cluster([newer, older]).Single().Key);
    }

    [Fact]
    public void Representative_prefers_the_direct_employer_advert()
    {
        var agency = Listing(company: "Acme Recruitment");
        var direct = Listing(company: "Ocado Technology", poster: PosterType.DirectEmployer);
        Assert.Same(direct, DuplicateClusterer.Cluster([agency, direct]).Single().Representative);
    }
}
