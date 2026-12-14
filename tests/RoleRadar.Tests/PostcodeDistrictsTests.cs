using System.Text.RegularExpressions;
using RoleRadar.Core;
using RoleRadar.Infrastructure.Places;

namespace RoleRadar.Tests;

/// <summary>The shipped file of Great Britain's postcode-district centres (#38), checked as data.</summary>
public partial class PostcodeDistrictsTests
{
    private static readonly PostcodeDistricts Data = PostcodeDistricts.Load();
    private static readonly string[] Header = PlaceReferenceData.Resource("gb-postcode-districts.csv")
        .ReplaceLineEndings("\n").Split('\n').TakeWhile(l => l.StartsWith('#')).ToArray();

    [Fact]
    public void Every_district_in_great_britain_has_one_centre_inside_great_britain()
    {
        Assert.InRange(Data.Count, 2800, 3000);   // 2,863 in Code-Point Open 2026-11
        Assert.All(Data.All, d =>
        {
            Assert.Matches(DistrictCode(), d.Key);
            Assert.False(PostcodeDistricts.IsNorthernIreland(d.Key), d.Key);
            Assert.InRange(d.Value.Latitude, 49.8, 60.9);    // Scilly to Shetland
            Assert.InRange(d.Value.Longitude, -8.7, 1.8);    // the Hebrides to Lowestoft
        });
    }

    [Theory]
    [InlineData("CB2", 52.2053, 0.1218, 3)]     // Cambridge
    [InlineData("EC1A", 51.5155, -0.0922, 2)]   // the City of London
    [InlineData("M1", 53.4808, -2.2426, 2)]     // Manchester
    [InlineData("G1", 55.8609, -4.2514, 2)]     // Glasgow
    [InlineData("TR18", 50.1188, -5.5376, 3)]   // Penzance
    [InlineData("KW15", 58.9810, -2.9605, 5)]   // Kirkwall, Orkney
    public void Spot_checks_put_districts_where_they_are(string district, double latitude, double longitude, double withinMiles) =>
        Assert.True(GeoDistance.Miles(Data.CentreOf(district)!.Value, new(latitude, longitude)) < withinMiles, district);

    [Fact]
    public void A_district_not_in_the_file_has_no_centre_and_case_does_not_matter()
    {
        Assert.Null(Data.CentreOf("ZZ9"));
        Assert.Null(Data.CentreOf("BT1"));   // Northern Ireland: looked up elsewhere
        Assert.Equal(Data.CentreOf("CB2"), Data.CentreOf("cb2"));
    }

    [Fact]
    public void The_file_credits_its_sources_and_names_the_release_the_committed_generator_used()
    {
        var header = string.Join("\n", Header);
        Assert.Contains("Contains OS data (c) Crown copyright and database right", header);
        Assert.Contains("Contains Royal Mail data (c) Royal Mail copyright and database right", header);
        Assert.Contains("Contains National Statistics data (c) Crown copyright and database right", header);
        Assert.Contains("Open Government Licence v3.0", header);

        var release = Regex.Match(header, @"OS Code-Point Open (\d{4}-\d{2})").Groups[1].Value;
        var generator = File.ReadAllText(Path.Combine(RepoRoot(), "tools", "postcode-districts", "generate.cs"));
        Assert.Contains($"Last run: Code-Point Open {release}", generator);
    }

    [Fact]
    public void The_about_page_gives_the_same_credits_as_the_file()
    {
        var about = File.ReadAllText(Path.Combine(RepoRoot(), "src", "RoleRadar.Web", "Components", "Pages", "About.razor"));
        var credits = Regex.Matches(string.Join(" ", Header), @"Contains [^.]+\.").Select(m => m.Value).ToList();

        Assert.Equal(3, credits.Count);
        Assert.All(credits, credit => Assert.Contains(credit, about));
        Assert.Contains("Open Government Licence v3.0", about);
    }

    [Fact]
    public void The_file_is_versioned_on_its_own_so_updating_it_never_rechecks_the_adverts_places()
    {
        Assert.Matches("^[0-9a-f]{12}$", Data.Version);
        Assert.DoesNotContain(Data.Version, PlaceReferenceData.Load().Version);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "RoleRadar.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("RoleRadar.slnx not found above the test output");
    }

    [GeneratedRegex("^[A-Z]{1,2}[0-9][A-Z0-9]?$")]
    private static partial Regex DistrictCode();
}
