using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class RelevanceTests
{
    [Theory]
    [InlineData("Senior .NET Developer", "Anything")]
    [InlineData("C# Engineer", "Anything")]
    [InlineData("Blazor Developer", "")]
    [InlineData("Software Engineer", "Build APIs in ASP.NET Core on Azure.")]
    [InlineData("Full Stack Developer", "React front end with a C# back end.")]
    [InlineData("Backend developer", "Snippet that never names the stack.")]
    [InlineData("Senior Dynamics 365 CE Developer", "")]
    [InlineData("Lead Software Engineer", "")]
    public void Dotnet_roles_are_kept(string title, string description) =>
        Assert.True(RelevanceFilter.IsRelevant(Listing(title, description: description)));

    [Theory]
    [InlineData("Recruitment Consultant - Bristol Accountancy Perms", "Recruit .NET developers for our clients.")]
    [InlineData("CAD Technician", "AutoCAD and Revit drawings.")]
    [InlineData("Python Software Engineer", "Django and PostgreSQL.")]
    [InlineData("C++ Software Engineer (C++ / MFC) - Contract", "")]
    [InlineData("Senior Revit Technician", "")]
    [InlineData("iOS Software Engineer", "")]
    [InlineData("Sales Executive", "Sell our C# training courses.")]
    public void Off_topic_results_are_dropped(string title, string description) =>
        Assert.False(RelevanceFilter.IsRelevant(Listing(title, description: description)));
}

public class PostcodeTests
{
    [Theory]
    [InlineData("M160TT", "M16 0TT")]
    [InlineData("ec3r 8ee", "EC3R 8EE")]
    [InlineData(" PE1 1BF ", "PE1 1BF")]
    public void Full_postcodes_are_normalised(string input, string expected)
    {
        Assert.True(UkPostcode.TryNormalise(input, out var postcode));
        Assert.Equal(expected, postcode);
    }

    [Theory]
    [InlineData("London")]
    [InlineData("M1")]
    [InlineData("Remote")]
    [InlineData("")]
    public void Towns_and_partial_codes_are_not_postcodes(string input) =>
        Assert.False(UkPostcode.TryNormalise(input, out _));
}

public class MultiLocationTests
{
    [Fact]
    public void One_advert_listed_under_several_towns_is_flagged_without_changing_the_score()
    {
        var single = Assert.Single(DuplicateClusterer.Cluster([Listing(location: "Leeds")]));
        var spread = Assert.Single(DuplicateClusterer.Cluster(
        [
            Listing(location: "Leeds"), Listing(location: "York"), Listing(location: "Hull"),
        ]));

        var flag = Assert.Single(SignalScorer.Score(spread, Now).Flags, f => f.Code == "multi-location");
        Assert.Contains("3 locations", flag.Message);
        Assert.Equal(3, spread.Locations.Count);
        Assert.Equal(SignalScorer.Score(single, Now).Score, SignalScorer.Score(spread, Now).Score);
    }
}
