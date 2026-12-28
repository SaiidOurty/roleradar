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
    public void Group_companies_cross_posting_the_identical_advert_are_one_role()
    {
        const string text = "Software Engineer - Mission Management Systems. Leonardo in Yeovil is seeking experienced " +
                            "software engineers to develop mission systems for helicopters using C# and .NET.";
        var listings = new[]
        {
            Listing("Software Engineer - Mission Management Systems", "Leonardo SpA", PosterType.DirectEmployer, "Yeovil", description: text),
            Listing("Software Engineer - Mission Management Systems", "Telespazio", PosterType.DirectEmployer, "Yeovil", description: text),
        };

        var cluster = Assert.Single(DuplicateClusterer.Cluster(listings));
        Assert.Equal(2, cluster.Posters.Count);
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

    private const string AgencyStackBoilerplate =
        "(Tech stack: .NET 10, ASP.NET Core, C# 14, Azure, Angular, TypeScript, EF Core, RESTful APIs, " +
        "Microservices, Docker, Kubernetes, CI/CD, Programmer, Full Stack Engineer, Architect) We are pleased to " +
        "be working with a fantastic client who are looking for talented developers to join their growing team.";

    private static readonly string[] AgencyClients =
    [
        "Global record label in Salford rebuilding its royalty statements platform for artists worldwide.",
        "World class entertainment company in Farnham modernising ticketing and venue booking systems.",
        "Internet icon in Manchester scaling recommendation services for millions of daily shoppers.",
        "Insurance market pioneer in the City replacing a legacy claims engine with cloud services.",
        "Healthcare scale-up in Leeds building patient triage tooling for NHS partner trusts.",
    ];

    [Fact]
    public void An_agency_advertising_many_different_jobs_under_one_title_is_not_one_role()
    {
        var listings = AgencyClients
            .Select((client, i) => Listing(".NET Developer", "Noir", location: "EC3R8EE",
                min: 45_000 + i * 5_000, max: 70_000, description: $"{client} {AgencyStackBoilerplate}", firstSeenDaysAgo: 0))
            .ToArray();

        var clusters = DuplicateClusterer.Cluster(listings);

        Assert.Equal(AgencyClients.Length, clusters.Count);
        Assert.All(clusters, c => Assert.Equal(0, c.RepostCount));
    }

    [Fact]
    public void Short_client_intros_on_a_long_shared_template_are_still_different_jobs()
    {
        string[] intros = ["Leading E-Book Firm - Leicester", "Global Record Label - Salford", "Online Retail Giant - Leeds", "Fintech Unicorn - London"];
        var template = string.Concat(Enumerable.Repeat(AgencyStackBoilerplate + " ", 3));
        var listings = intros
            .Select(intro => Listing(".NET Developer", "Noir", location: "EC3R8EE", description: $".NET Developer - {intro} {template}", firstSeenDaysAgo: 0))
            .ToArray();

        Assert.Equal(intros.Length, DuplicateClusterer.Cluster(listings).Count);
    }

    [Fact]
    public void An_identical_agency_advert_posted_again_weeks_later_is_a_repost()
    {
        var text = $".NET Developer - Leading E-Book Firm - Leicester {AgencyStackBoilerplate}";
        var others = AgencyClients.Select(c => Listing(".NET Developer", "Noir", description: $"{c} {AgencyStackBoilerplate}", firstSeenDaysAgo: 0));
        var listings = others
            .Append(Listing(".NET Developer", "Noir", location: "LE11AJ", description: text, firstSeenDaysAgo: 28))
            .Append(Listing(".NET Developer", "Noir", location: "LE11AJ", description: text, firstSeenDaysAgo: 0))
            .ToArray();

        var clusters = DuplicateClusterer.Cluster(listings);

        Assert.Equal(AgencyClients.Length + 1, clusters.Count);
        Assert.Equal(1, clusters.Single(c => c.Listings.Count == 2).RepostCount);
    }

    [Fact]
    public void Shared_agency_boilerplate_does_not_link_to_another_agencys_different_job()
    {
        var noir = AgencyClients
            .Select(client => Listing(".NET Developer", "Noir", location: "London", description: $"{client} {AgencyStackBoilerplate}"))
            .ToList();
        var other = Listing(".NET Developer", "Bright Talent", location: "London",
            description: $"Retail bank in Canary Wharf hiring for payments reconciliation services. {AgencyStackBoilerplate}");

        var clusters = DuplicateClusterer.Cluster([.. noir, other]);

        Assert.Equal(noir.Count + 1, clusters.Count);
    }

    [Fact]
    public void Generic_titles_from_different_agencies_need_matching_text_not_just_title_and_place()
    {
        var listings = new[]
        {
            Listing(".NET Developer", "Acme Recruitment", location: "London", description: "Trading platform team at a hedge fund."),
            Listing(".NET Developer", "Bright Talent", location: "London", description: "Charity donor management system rebuild."),
        };
        Assert.Equal(2, DuplicateClusterer.Cluster(listings).Count);
    }

    [Fact]
    public void The_same_advert_published_in_two_cities_on_one_day_is_not_a_repost()
    {
        var listings = new[]
        {
            Listing("Senior .NET Developer", "Acme Recruitment", location: "Leeds", firstSeenDaysAgo: 2),
            Listing("Senior .NET Developer", "Acme Recruitment", location: "York", firstSeenDaysAgo: 2),
        };

        var cluster = Assert.Single(DuplicateClusterer.Cluster(listings));
        Assert.Equal(0, cluster.RepostCount);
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

    [Fact]
    public void A_town_and_its_county_are_one_area_when_two_advertisers_post_the_same_specific_job()
    {
        // Round 3, PR 03: "Leicester" and "Leicestershire" (Harnham 57617575 and 57608779) are one area. Harnham's own two
        // adverts merge once both are read in full (their text fingerprints match, whatever the town); this is the
        // weakest-evidence path, where two agencies post a near-identical, specific title in one area at the same pay.
        var leicester = Listing("Graduate Data Analyst SQL Power BI", "Harnham", location: "Leicester", min: 30_000, max: 37_000,
            description: "Join a growing insurer building reporting.", externalId: "57617575");
        var county = Listing("Graduate Data Analyst SQL Power BI", "Hays", location: "Leicestershire", min: 30_000, max: 37_000,
            description: "An exciting opportunity for an analyst at a leading business.", externalId: "57608779");
        var elsewhere = Listing("Graduate Data Analyst SQL Power BI", "Hays", location: "Nottingham", min: 30_000, max: 37_000,
            description: "An exciting opportunity for an analyst at a leading business.");

        Assert.Single(DuplicateClusterer.Cluster([leicester, county]));
        Assert.Equal(2, DuplicateClusterer.Cluster([leicester, elsewhere]).Count);
    }
}
