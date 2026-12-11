using RoleRadar.Core;
using static RoleRadar.Tests.TestData;

namespace RoleRadar.Tests;

public class OnsBenchmarksTests
{
    private static RoleCluster Cluster(string title, string category = "dotnet") =>
        new() { Key = "k", Listings = [Listing(title: title)], Category = category };

    private static RoleView Role(string title, decimal min, decimal max, string category = "dotnet") =>
        new(new RoleCluster { Key = Guid.NewGuid().ToString(), Listings = [Listing(title: title, min: min, max: max)], Category = category },
            new RoleSignal(70, Verdict.LikelyReal, []), null);

    [Theory]
    [InlineData("Senior .NET Developer", "dotnet", "2134")]
    [InlineData("Solutions Architect", "dotnet", "2133")]
    [InlineData("Data Analyst", "data", "3544")]
    [InlineData("Data Engineer", "data", "2134")]
    [InlineData("Penetration Tester", "security", "2135")]
    [InlineData("Test Automation Engineer", "qa", "2136")]
    [InlineData("DevOps Engineer", "cloud", "2139")]
    [InlineData("Head of Engineering", "dotnet", "2132")]
    [InlineData("Technical Project Manager", "dotnet", "2131")]
    public void Roles_are_matched_to_an_occupation_by_title_then_category(string title, string category, string code) =>
        Assert.Equal(code, OnsBenchmarks.For(Cluster(title, category)).Code);

    [Fact]
    public void Every_occupation_has_a_median_and_percentiles_in_order()
    {
        foreach (var o in OnsBenchmarks.Occupations)
        {
            Assert.Contains(o.Percentiles, p => p.Percentile == 50);
            Assert.Equal(o.Percentiles.OrderBy(p => p.Percentile).Select(p => p.Pay), o.Percentiles.Select(p => p.Pay));
        }
        Assert.Equal(59_863m, OnsBenchmarks.Get("2134").Median);
    }

    [Fact]
    public void Position_interpolates_between_published_percentiles()
    {
        var devs = OnsBenchmarks.Get("2134"); // 40th 53,009, median 59,863, 60th 67,275, 90th 114,051, 10th 33,352

        Assert.Equal(new PayPosition(50, false, false), OnsBenchmarks.Position(devs, 59_863m));
        Assert.Equal(55, OnsBenchmarks.Position(devs, (59_863m + 67_275m) / 2).Percentile);
        Assert.Equal(new PayPosition(10, true, false), OnsBenchmarks.Position(devs, 25_000m));
        Assert.Equal(new PayPosition(90, false, true), OnsBenchmarks.Position(devs, 150_000m));
        // Testers have only the 30th to 60th published.
        Assert.Equal(new PayPosition(60, false, true), OnsBenchmarks.Position(OnsBenchmarks.Get("2136"), 55_000m));
    }

    [Fact]
    public void Compare_groups_salaried_roles_by_occupation_and_skips_small_groups_and_day_rates()
    {
        var roles = Enumerable.Range(0, 5).Select(i => Role(".NET Developer", 50_000m + i * 5_000m, 60_000m + i * 5_000m))
            .Append(Role("Contract C# Developer", 500m, 600m))                              // day rate: ignored
            .Append(Role("Data Analyst", 35_000m, 40_000m, "data"))                         // only one: below the minimum
            .ToList();

        var result = OnsBenchmarks.Compare(roles);

        var devs = Assert.Single(result);
        Assert.Equal("2134", devs.Occupation.Code);
        Assert.Equal(5, devs.Roles);
        Assert.Equal(65_000m, devs.AdvertisedMedian);
        Assert.Equal(65_000m - 59_863m, devs.Gap);
        Assert.Equal("around the 57th percentile", OnsBenchmarks.Describe(devs.Position));
    }

    [Theory]
    [InlineData(1, "1st")] [InlineData(2, "2nd")] [InlineData(3, "3rd")] [InlineData(11, "11th")] [InlineData(57, "57th")] [InlineData(90, "90th")]
    public void Ordinals_read_naturally(int n, string text) => Assert.Equal(text, OnsBenchmarks.Ordinal(n));
}
