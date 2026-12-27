using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

/// <summary>Round 3, PR 10: "Check an advert" shows the three closest tracked roles and why, not "no similar role".</summary>
public class AdvertLikenessTests
{
    private const string JuniorDotnet =
        "We are looking for a Junior .NET Developer to join our team in Peterborough. You will work with C#, ASP.NET Core and SQL Server " +
        "on our customer portal, with mentoring from senior engineers. Hybrid, two days a week in the office.";

    private static MarketSnapshot Snapshot(params JobListing[] adverts) => MarketAnalyzer.Analyze(adverts, Now);

    [Fact]
    public void A_junior_dotnet_advert_in_peterborough_finds_the_peterborough_dotnet_roles()
    {
        // The round 3 test: a genuine junior .NET advert in Peterborough said "No similar role".
        var snapshot = Snapshot(
            Listing(".NET Developer", company: "Anglian Software", location: "Peterborough", description: "Building internal tools in C# and Azure."),
            Listing("Junior C# Developer", company: "Fen Systems", location: "Leeds", description: "Graduate role writing C# services."),
            Listing("Python Data Engineer", company: "Data Co", location: "Peterborough", description: "Pipelines in Python and Airflow."));

        var closest = snapshot.SimilarTo("Junior .NET Developer", JuniorDotnet);

        Assert.Equal(".NET Developer", closest[0].Role.Cluster.Title);
        Assert.Equal(LikenessKind.SimilarTitleSameArea, closest[0].Kind);
        Assert.DoesNotContain(closest, c => c.Role.Cluster.Title == "Python Data Engineer");
    }

    [Fact]
    public void The_same_advertiser_and_title_comes_first()
    {
        var snapshot = Snapshot(
            Listing("Junior .NET Developer", company: "Anglian Software", location: "Peterborough"),
            Listing("Junior .NET Developer", company: "Other Agency", location: "Leeds"));

        var closest = snapshot.SimilarTo("Junior .NET Developer", "Anglian Software are hiring a Junior .NET Developer.");

        Assert.Equal(LikenessKind.SameAdvertiserAndTitle, closest[0].Kind);
        Assert.Equal("Anglian Software", closest[0].Role.Cluster.Posters[0]);
    }

    [Fact]
    public void The_same_wording_is_similar_text()
    {
        var advert = Listing("Platform Engineer", company: "Acme", description: CloudPlatformAd);

        var closest = Snapshot(advert).SimilarTo("", advert.Description);

        Assert.Equal(LikenessKind.SimilarText, Assert.Single(closest).Kind);
    }

    [Fact]
    public void At_most_three_and_none_when_nothing_is_close()
    {
        string[] towns = ["Leeds", "Bristol", "Norwich", "Cardiff", "Glasgow"];
        var snapshot = Snapshot(towns.Select((town, i) => Listing(".NET Developer", company: $"Firm {i}", location: town, description: $"Work in {town}.")).ToArray());

        Assert.Equal(3, snapshot.SimilarTo(".NET Developer", "").Count);
        Assert.Empty(snapshot.SimilarTo("Head Chef", "Busy kitchen in Bath, fresh seasonal menu."));
    }
}
